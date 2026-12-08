using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Plugin.Marquee.Configuration;
using Jellyfin.Plugin.Marquee.Model;
using Jellyfin.Plugin.Marquee.Selection;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Marquee.Services;

/// <summary>One server-sent event.</summary>
/// <param name="Event">The event name: state or config.</param>
/// <param name="Data">The JSON payload.</param>
public sealed record SseMessage(string Event, string Data);

/// <summary>
/// Owns the now-playing state of every open display. Playback events mark it dirty; a 500 ms tick rebuilds the
/// states (so there is at most one update per 500 ms) and pushes the ones that changed to that display's listeners.
/// Each distinct <c>?user=</c>/<c>?device=</c> filter is a channel with its own pinned session.
/// </summary>
public sealed class NowPlayingService : BackgroundService
{
    /// <summary>How long a display keeps the last title after playback ends, so the gap between episodes never shows Intermission.</summary>
    internal static readonly TimeSpan IntermissionGrace = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan IdleRebuild = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ChannelIdleLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ComingSoonLifetime = TimeSpan.FromMinutes(10);

    private readonly SessionWatcher _watcher;
    private readonly StateBuilder _builder;
    private readonly TmdbClient _tmdb;
    private readonly FanartClient _fanart;
    private readonly ServerLogoStore _serverLogo;
    private readonly ILogger<NowPlayingService> _logger;
    private readonly object _gate = new();
    private readonly Dictionary<string, DisplayChannel> _channels = new(StringComparer.Ordinal);
    private readonly SessionSelector _selector = new();

    private HashSet<Guid> _allowedImages = [];
    private HashSet<Guid> _previousAllowedImages = [];
    private IReadOnlyList<ComingSoonItem>? _comingSoon;
    private HashSet<Guid> _comingSoonImages = [];
    private DateTime _comingSoonAt = DateTime.MinValue;
    private DateTime _lastBuild = DateTime.MinValue;
    private volatile bool _dirty = true;

    public NowPlayingService(SessionWatcher watcher, StateBuilder builder, TmdbClient tmdb, FanartClient fanart, ServerLogoStore serverLogo, ILogger<NowPlayingService> logger)
    {
        _serverLogo = serverLogo;
        _watcher = watcher;
        _builder = builder;
        _tmdb = tmdb;
        _fanart = fanart;
        _logger = logger;
    }

    private static PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>Asks for a rebuild on the next tick.</summary>
    public void MarkDirty() => _dirty = true;

    /// <summary>The current state JSON for a display.</summary>
    public string CurrentJson(DisplayFilter filter)
    {
        lock (_gate)
        {
            var channel = Open(filter);
            if (channel.LastJson is null)
            {
                RebuildLocked(DateTime.UtcNow);
            }

            return channel.LastJson ?? "{}";
        }
    }

    /// <summary>Opens a live subscription for a display. The current state is queued first.</summary>
    public Subscription Subscribe(DisplayFilter filter)
    {
        var queue = Channel.CreateBounded<SseMessage>(new BoundedChannelOptions(16)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });

        lock (_gate)
        {
            var channel = Open(filter);
            if (channel.LastJson is null)
            {
                RebuildLocked(DateTime.UtcNow);
            }

            channel.Subscribers.Add(queue);
            queue.Writer.TryWrite(new SseMessage("state", channel.LastJson ?? "{}"));
        }

        return new Subscription(queue.Reader, () =>
        {
            lock (_gate)
            {
                if (_channels.TryGetValue(filter.Key, out var channel))
                {
                    channel.Subscribers.Remove(queue);
                    channel.LastTouched = DateTime.UtcNow;
                }
            }

            queue.Writer.TryComplete();
        });
    }

    /// <summary>True when the item's image is on some display now (or was a moment ago): the image routes serve nothing else.</summary>
    public bool IsImageAllowed(Guid itemId)
    {
        lock (_gate)
        {
            return _allowedImages.Contains(itemId) || _previousAllowedImages.Contains(itemId) || _comingSoonImages.Contains(itemId);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _watcher.Changed += OnChanged;
        _tmdb.RatingArrived += OnChanged;
        _fanart.ArtworkArrived += OnChanged;
        _serverLogo.Changed += OnChanged;
        var plugin = Plugin.Instance;
        if (plugin is not null)
        {
            plugin.ConfigurationChanged += OnConfigurationChanged;
        }

        try
        {
            using var timer = new PeriodicTimer(Tick);
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                var now = DateTime.UtcNow;
                if (!_dirty && now - _lastBuild < IdleRebuild)
                {
                    continue;
                }

                lock (_gate)
                {
                    RebuildLocked(now);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Server shutting down.
        }
        finally
        {
            _watcher.Changed -= OnChanged;
            _tmdb.RatingArrived -= OnChanged;
            _fanart.ArtworkArrived -= OnChanged;
            _serverLogo.Changed -= OnChanged;
            if (plugin is not null)
            {
                plugin.ConfigurationChanged -= OnConfigurationChanged;
            }

            lock (_gate)
            {
                foreach (var subscriber in _channels.Values.SelectMany(c => c.Subscribers))
                {
                    subscriber.Writer.TryComplete();
                }
            }
        }
    }

    private void OnChanged(object? sender, EventArgs e) => MarkDirty();

    private void OnConfigurationChanged(object? sender, BasePluginConfiguration e)
    {
        lock (_gate)
        {
            _comingSoonAt = DateTime.MinValue;
            foreach (var channel in _channels.Values)
            {
                channel.LastCore = null;
                foreach (var subscriber in channel.Subscribers)
                {
                    // The page reloads itself to pick up layout and bulb settings.
                    subscriber.Writer.TryWrite(new SseMessage("config", "{}"));
                }
            }
        }

        MarkDirty();
    }

    private DisplayChannel Open(DisplayFilter filter)
    {
        if (!_channels.TryGetValue(filter.Key, out var channel))
        {
            channel = new DisplayChannel(filter);
            _channels[filter.Key] = channel;
        }

        channel.LastTouched = DateTime.UtcNow;
        return channel;
    }

    private void RebuildLocked(DateTime now)
    {
        _dirty = false;
        _lastBuild = now;
        var config = Config;

        foreach (var idle in _channels.Values.Where(c => c.Subscribers.Count == 0 && now - c.LastTouched > ChannelIdleLifetime).ToList())
        {
            _channels.Remove(idle.Filter.Key);
            _selector.Forget(idle.Filter);
        }

        if (_channels.Count == 0)
        {
            return;
        }

        IReadOnlyList<CapturedSession> captured;
        try
        {
            captured = _watcher.Capture();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Marquee could not read Jellyfin's sessions");
            return;
        }

        var rules = new EligibilityRules(
            config.AllowedUsers,
            config.AllowedDevices,
            config.IgnorePausedAfterMinutes,
            config.ShowMovies,
            config.ShowEpisodes,
            config.ShowVideos,
            config.ShowAllMediaTypes);
        var eligible = captured.Where(c => rules.IsEligible(c.Snapshot, now)).ToList();
        var snapshots = eligible.Select(c => c.Snapshot).ToList();
        var sessions = eligible.ToDictionary(c => c.Snapshot.SessionId, c => c.Session, StringComparer.Ordinal);

        var allowed = new HashSet<Guid>();
        foreach (var channel in _channels.Values)
        {
            try
            {
                var next = Decide(channel, snapshots, sessions, config, now);
                if (next is not null)
                {
                    channel.ImageIds.Clear();
                    channel.ImageIds.UnionWith(next.Value.ImageIds);
                    Publish(channel, next.Value.State, now);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Marquee could not build the state for display {Display}", channel.Filter.Key);
            }

            allowed.UnionWith(channel.ImageIds);
        }

        _previousAllowedImages = _allowedImages;
        _allowedImages = allowed;
    }

    private (NowPlayingState State, HashSet<Guid> ImageIds)? Decide(
        DisplayChannel channel,
        List<SessionSnapshot> snapshots,
        Dictionary<string, MediaBrowser.Controller.Session.SessionInfo> sessions,
        PluginConfiguration config,
        DateTime now)
    {
        var imageIds = new HashSet<Guid>();
        var pick = _selector.Select(channel.Filter, snapshots);
        if (pick is not null && sessions.TryGetValue(pick.SessionId, out var session))
        {
            channel.EmptySince = null;
            return (_builder.BuildPlaying(pick, session, config, imageIds), imageIds);
        }

        channel.EmptySince ??= now;
        if (channel.LastState is { State: "playing" or "paused" } && now - channel.EmptySince < IntermissionGrace)
        {
            return null; // Keep showing the last title for a moment: the next episode may be about to start.
        }

        return (_builder.BuildIntermission(config, ComingSoon(config, now)), _comingSoonImages);
    }

    private IReadOnlyList<ComingSoonItem>? ComingSoon(PluginConfiguration config, DateTime now)
    {
        if (config.IntermissionContent != IntermissionContent.ComingSoon)
        {
            return null;
        }

        if (_comingSoon is null || now - _comingSoonAt > ComingSoonLifetime)
        {
            var ids = new HashSet<Guid>();
            _comingSoon = _builder.BuildComingSoon(ids);
            _comingSoonImages = ids;
            _comingSoonAt = now;
        }

        return _comingSoon;
    }

    private static void Publish(DisplayChannel channel, NowPlayingState state, DateTime now)
    {
        var core = JsonSerializer.Serialize(state, NowPlayingState.JsonOptions);
        if (core == channel.LastCore)
        {
            return;
        }

        var stamped = state with { UpdatedAt = DateTime.SpecifyKind(new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond)), DateTimeKind.Utc) };
        channel.LastCore = core;
        channel.LastState = stamped;
        channel.LastJson = JsonSerializer.Serialize(stamped, NowPlayingState.JsonOptions);
        foreach (var subscriber in channel.Subscribers)
        {
            subscriber.Writer.TryWrite(new SseMessage("state", channel.LastJson));
        }
    }

    /// <summary>A live display subscription; dispose it when the display disconnects.</summary>
    public sealed class Subscription : IDisposable
    {
        private readonly Action _dispose;
        private int _disposed;

        internal Subscription(ChannelReader<SseMessage> reader, Action dispose)
        {
            Reader = reader;
            _dispose = dispose;
        }

        public ChannelReader<SseMessage> Reader { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _dispose();
            }
        }
    }

    private sealed class DisplayChannel
    {
        public DisplayChannel(DisplayFilter filter) => Filter = filter;

        public DisplayFilter Filter { get; }

        public List<Channel<SseMessage>> Subscribers { get; } = [];

        public HashSet<Guid> ImageIds { get; } = [];

        public DateTime LastTouched { get; set; }

        public DateTime? EmptySince { get; set; }

        public NowPlayingState? LastState { get; set; }

        public string? LastCore { get; set; }

        public string? LastJson { get; set; }
    }
}
