using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Marquee.Selection;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Marquee.Services;

/// <summary>A playing session as captured: the testable snapshot plus Jellyfin's own object for the state builder.</summary>
/// <param name="Snapshot">The fields the selection rules look at.</param>
/// <param name="Session">Jellyfin's session.</param>
public sealed record CapturedSession(SessionSnapshot Snapshot, SessionInfo Session);

/// <summary>
/// Listens to Jellyfin's playback events, remembers when each session started its current item, and captures the
/// playing sessions on demand. It raises <see cref="Changed"/> on every event; the now-playing service debounces.
/// </summary>
public sealed class SessionWatcher : IHostedService
{
    private readonly ISessionManager _sessionManager;
    private readonly ILogger<SessionWatcher> _logger;
    private readonly ConcurrentDictionary<string, (Guid ItemId, DateTime StartedAt)> _starts = new(StringComparer.Ordinal);

    public SessionWatcher(ISessionManager sessionManager, ILogger<SessionWatcher> logger)
    {
        _sessionManager = sessionManager;
        _logger = logger;
    }

    /// <summary>Raised whenever playback starts, progresses, pauses, stops or a session ends.</summary>
    public event EventHandler? Changed;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStart += OnPlaybackStart;
        _sessionManager.PlaybackProgress += OnPlaybackProgress;
        _sessionManager.PlaybackStopped += OnPlaybackStopped;
        _sessionManager.SessionStarted += OnSessionChanged;
        _sessionManager.SessionEnded += OnSessionEnded;
        _logger.LogInformation("Marquee is watching playback; the display is at /Marquee/");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStart -= OnPlaybackStart;
        _sessionManager.PlaybackProgress -= OnPlaybackProgress;
        _sessionManager.PlaybackStopped -= OnPlaybackStopped;
        _sessionManager.SessionStarted -= OnSessionChanged;
        _sessionManager.SessionEnded -= OnSessionEnded;
        return Task.CompletedTask;
    }

    /// <summary>Captures every session that has something playing right now.</summary>
    public IReadOnlyList<CapturedSession> Capture()
    {
        var now = DateTime.UtcNow;
        var result = new List<CapturedSession>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var session in _sessionManager.Sessions)
        {
            var dto = session.NowPlayingItem;
            if (dto is null || string.IsNullOrEmpty(session.Id))
            {
                continue;
            }

            var full = session.FullNowPlayingItem;
            var itemId = full?.Id ?? dto.Id;
            var kind = full?.GetBaseItemKind() ?? dto.Type;
            var started = _starts.AddOrUpdate(
                session.Id,
                (itemId, now),
                (_, old) => old.ItemId == itemId ? old : (itemId, now)).StartedAt;
            seen.Add(session.Id);

            var isPaused = session.PlayState?.IsPaused ?? false;
            var snapshot = new SessionSnapshot(
                session.Id,
                session.UserName,
                session.DeviceName,
                session.Client,
                session.DeviceId,
                itemId,
                Categorize(kind),
                isPaused,
                isPaused ? session.LastPausedDate ?? now : null,
                started);
            result.Add(new CapturedSession(snapshot, session));
        }

        foreach (var stale in _starts.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _starts.TryRemove(stale, out _);
        }

        return result;
    }

    /// <summary>Maps Jellyfin's item kind onto the categories the config page offers.</summary>
    internal static MediaCategory Categorize(BaseItemKind kind) => kind switch
    {
        BaseItemKind.Movie => MediaCategory.Movie,
        BaseItemKind.Episode => MediaCategory.Episode,
        BaseItemKind.Video or BaseItemKind.MusicVideo or BaseItemKind.Trailer => MediaCategory.Video,
        _ => MediaCategory.Other,
    };

    private void OnPlaybackStart(object? sender, PlaybackProgressEventArgs e)
    {
        if (e.Session?.Id is { Length: > 0 } id)
        {
            var itemId = e.Item?.Id ?? e.Session.FullNowPlayingItem?.Id ?? Guid.Empty;
            _starts[id] = (itemId, DateTime.UtcNow);
        }

        Raise();
    }

    private void OnPlaybackProgress(object? sender, PlaybackProgressEventArgs e) => Raise();

    private void OnPlaybackStopped(object? sender, PlaybackStopEventArgs e) => Raise();

    private void OnSessionChanged(object? sender, SessionEventArgs e) => Raise();

    private void OnSessionEnded(object? sender, SessionEventArgs e)
    {
        if (e.SessionInfo?.Id is { Length: > 0 } id)
        {
            _starts.TryRemove(id, out _);
        }

        Raise();
    }

    private void Raise()
    {
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Marquee could not handle a playback event");
        }
    }
}
