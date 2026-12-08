using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Marquee.Configuration;
using Jellyfin.Plugin.Marquee.Model;
using Jellyfin.Plugin.Marquee.Selection;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Marquee.Services;

/// <summary>Turns a Jellyfin session into the display's <see cref="NowPlayingState"/>, and renders its images.</summary>
public sealed class StateBuilder
{
    private const string TmdbKey = "Tmdb";
    private const string TvdbKey = "Tvdb";
    private const string ImdbKey = "Imdb";

    private readonly ILibraryManager _libraryManager;
    private readonly IImageProcessor _imageProcessor;
    private readonly IServerApplicationHost _host;
    private readonly TmdbClient _tmdb;
    private readonly FanartClient _fanart;
    private readonly ServerLogoStore _serverLogo;
    private readonly IUserManager _userManager;
    private readonly ILogger<StateBuilder> _logger;

    public StateBuilder(
        ILibraryManager libraryManager,
        IImageProcessor imageProcessor,
        IServerApplicationHost host,
        TmdbClient tmdb,
        FanartClient fanart,
        ServerLogoStore serverLogo,
        IUserManager userManager,
        ILogger<StateBuilder> logger)
    {
        _serverLogo = serverLogo;
        _userManager = userManager;
        _libraryManager = libraryManager;
        _imageProcessor = imageProcessor;
        _host = host;
        _tmdb = tmdb;
        _fanart = fanart;
        _logger = logger;
    }

    /// <summary>Gets the server's friendly name (Dashboard, General), or the host name.</summary>
    public string ServerName => string.IsNullOrWhiteSpace(_host.FriendlyName) ? Environment.MachineName : _host.FriendlyName;

    private static readonly ImageType[] LogoFirst = [ImageType.Logo, ImageType.Art];
    private static readonly ImageType[] ArtFirst = [ImageType.Art, ImageType.Logo];

    /// <summary>The server logo URL, when one is uploaded and the setting shows it.</summary>
    public string? ServerLogoUrl(PluginConfiguration config) => config.ShowServerLogo ? _serverLogo.Url : null;

    /// <summary>The path and MIME type of a user's profile picture, if they have one.</summary>
    public (string Path, string MimeType)? UserImage(Guid userId)
    {
        var path = _userManager.GetUserById(userId)?.ProfileImage?.Path;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        var mime = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            _ => "image/jpeg",
        };
        return (path, mime);
    }

    /// <summary>Builds the playing or paused state for a session. Image ids it references are added to <paramref name="imageIds"/>.</summary>
    public NowPlayingState BuildPlaying(SessionSnapshot snapshot, SessionInfo session, PluginConfiguration config, ISet<Guid> imageIds)
    {
        var item = session.FullNowPlayingItem ?? _libraryManager.GetItemById(snapshot.ItemId);
        var dto = session.NowPlayingItem;
        var kind = item?.GetBaseItemKind() ?? dto?.Type ?? BaseItemKind.Video;
        var episode = item as Episode;

        var runtimeTicks = item?.RunTimeTicks ?? dto?.RunTimeTicks;
        var positionTicks = session.PlayState?.PositionTicks;

        string? title = episode is not null
            ? FirstNonEmpty(episode.SeriesName, episode.Series?.Name)
            : FirstNonEmpty(item?.Name, dto?.Name);
        if (episode is not null && title is null)
        {
            title = FirstNonEmpty(dto?.SeriesName, episode.Name);
        }

        title ??= FileTitle(item?.Path ?? dto?.Path) ?? "Feature Presentation";

        var (posterUrl, backdropUrl) = item is null ? (null, null) : ResolveImages(item, config, imageIds);
        var titleArt = item is null ? null : ResolveTitleArt(item, config, imageIds);

        // fanart.tv, when on and it has something: otherwise (or until it answers) Jellyfin's own images stay.
        if (item is not null && Fanart(item, episode, config) is { } fanart)
        {
            if (config.FanartPosters && FanartPoster(fanart, episode, config) is { } poster)
            {
                posterUrl = _fanart.ImageUrl(poster);
            }

            if (config.TitleStyle != TitleStyle.Text && config.FanartTitleArt && FanartTitleArt(fanart, episode is not null, config) is { } art)
            {
                titleArt = (_fanart.ImageUrl(art.Url), art.Type);
            }
        }
        var userName = config.HideUser ? null : NullIfEmpty(snapshot.UserName);
        var userImageUrl = userName is not null && config.WatcherStyle != WatcherStyle.Name ? UserImageUrl(session, imageIds) : null;

        return new NowPlayingState
        {
            State = snapshot.IsPaused ? "paused" : "playing",
            Server = ServerName,
            ServerLogoUrl = ServerLogoUrl(config),
            User = userName,
            UserImageUrl = userImageUrl,
            ShowUserName = userImageUrl is null || config.WatcherStyle != WatcherStyle.Picture,
            TitleArtUrl = titleArt?.Url,
            TitleArtType = titleArt?.Type.ToString(),
            Type = kind.ToString(),
            ItemKey = snapshot.ItemId.ToString("N", CultureInfo.InvariantCulture),
            GroupKey = (episode?.SeriesId is { } seriesId && seriesId != Guid.Empty ? seriesId : snapshot.ItemId).ToString("N", CultureInfo.InvariantCulture),
            Title = title,
            Year = kind == BaseItemKind.Movie && config.ShowYear ? item?.ProductionYear ?? dto?.ProductionYear : null,
            Season = episode?.ParentIndexNumber ?? (kind == BaseItemKind.Episode ? dto?.ParentIndexNumber : null),
            Episode = episode?.IndexNumber ?? (kind == BaseItemKind.Episode ? dto?.IndexNumber : null),
            EpisodeEnd = episode?.IndexNumberEnd,
            EpisodeTitle = kind == BaseItemKind.Episode ? NullIfEmpty(episode?.Name ?? dto?.Name) : null,
            RuntimeMinutes = TicksToMinutes(runtimeTicks),
            PositionMinutes = TicksToMinutes(positionTicks, allowZero: true),
            Progress = Progress(positionTicks, runtimeTicks),
            TmdbScore = item is not null && kind is BaseItemKind.Movie or BaseItemKind.Episode ? Score(item, episode, config) : null,
            PosterUrl = posterUrl,
            BackdropUrl = config.BlurredBackdrop ? backdropUrl : null,
        };
    }

    /// <summary>The Intermission state.</summary>
    public NowPlayingState BuildIntermission(PluginConfiguration config, IReadOnlyList<ComingSoonItem>? comingSoon) => new()
    {
        State = "intermission",
        Server = ServerName,
        ServerLogoUrl = ServerLogoUrl(config),
        ComingSoon = config.IntermissionContent == IntermissionContent.ComingSoon && comingSoon is { Count: > 0 } ? comingSoon : null,
    };

    /// <summary>Recently added movies and series with a poster, newest first.</summary>
    public IReadOnlyList<ComingSoonItem> BuildComingSoon(ISet<Guid> imageIds)
    {
        var result = new List<ComingSoonItem>();
        try
        {
            var items = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
                Recursive = true,
                OrderBy = [(ItemSortBy.DateCreated, SortOrder.Descending)],
                ImageTypes = [ImageType.Primary],
                Limit = 12,
            });

            foreach (var item in items)
            {
                var info = item.GetImageInfo(ImageType.Primary, 0);
                if (info is null || string.IsNullOrEmpty(item.Name))
                {
                    continue;
                }

                imageIds.Add(item.Id);
                result.Add(new ComingSoonItem(item.Name, item.ProductionYear, ImageUrl("poster", item, ImageType.Primary, info)));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Marquee could not list recently added items for Coming Soon");
        }

        return result;
    }

    /// <summary>Resizes (and for backdrops blurs) an item's image through Jellyfin's image cache.</summary>
    public async Task<(string Path, string MimeType)?> RenderImageAsync(Guid itemId, ImageType type, int maxHeight, int? blur, bool acceptsWebp)
    {
        var item = _libraryManager.GetItemById(itemId);
        var info = item?.GetImageInfo(type, 0);
        if (item is null || info is null || !info.IsLocalFile)
        {
            return null;
        }

        var options = new ImageProcessingOptions
        {
            Item = item,
            ItemId = item.Id,
            Image = info,
            ImageIndex = 0,
            MaxHeight = maxHeight,
            Quality = 90,
            Blur = blur,
            // Clear logos and clear art are transparent: never flatten them to JPEG.
            SupportedOutputFormats = type is ImageType.Logo or ImageType.Art
                ? (acceptsWebp ? [ImageFormat.Webp, ImageFormat.Png] : [ImageFormat.Png])
                : (acceptsWebp ? [ImageFormat.Webp, ImageFormat.Jpg] : [ImageFormat.Jpg]),
        };

        var (path, mimeType, _) = await _imageProcessor.ProcessImage(options).ConfigureAwait(false);
        return string.IsNullOrEmpty(path) ? null : (path, string.IsNullOrEmpty(mimeType) ? "image/jpeg" : mimeType);
    }

    /// <summary>Runtime ticks to whole minutes (÷ 600,000,000).</summary>
    internal static int? TicksToMinutes(long? ticks, bool allowZero = false)
    {
        if (ticks is not { } t || t < 0)
        {
            return null;
        }

        var minutes = (int)Math.Round(t / 600_000_000d, MidpointRounding.AwayFromZero);
        return minutes == 0 && !allowZero ? null : minutes;
    }

    /// <summary>Played fraction, rounded to half a percent.</summary>
    internal static double? Progress(long? position, long? runtime)
    {
        if (position is not { } p || runtime is not { } r || r <= 0)
        {
            return null;
        }

        return Math.Round(Math.Clamp((double)p / r, 0, 1) * 200) / 200;
    }

    private static string? FileTitle(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        try
        {
            return NullIfEmpty(Path.GetFileNameWithoutExtension(path));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string? TmdbId(BaseItem? item) =>
        item?.ProviderIds is { } ids && ids.TryGetValue(TmdbKey, out var id) && !string.IsNullOrWhiteSpace(id) ? id : null;

    private static double? Round(double? score) => score is > 0 and <= 10 ? Math.Round(score.Value, 1) : null;

    private double? Score(BaseItem item, Episode? episode, PluginConfiguration config)
    {
        var series = episode?.Series;

        // Jellyfin's rating counts as the TMDB score when the item is matched to TMDB.
        var hasTmdb = TmdbId(item) is not null || TmdbId(series) is not null;
        var jellyfin = hasTmdb ? Round(item.CommunityRating) : null;

        if (config.ScoreSource == ScoreSource.JellyfinOnly || string.IsNullOrWhiteSpace(config.TmdbApiKey))
        {
            return jellyfin;
        }

        if (config.ScoreSource == ScoreSource.JellyfinThenTmdb && jellyfin is not null)
        {
            return jellyfin;
        }

        var live = LiveScore(item, episode, series, config);
        return config.ScoreSource == ScoreSource.TmdbFirst ? live ?? jellyfin : jellyfin ?? live;
    }

    private double? LiveScore(BaseItem item, Episode? episode, BaseItem? series, PluginConfiguration config)
    {
        if (episode is null)
        {
            var movieId = TmdbId(item);
            return movieId is not null && _tmdb.TryGet(TmdbClient.MoviePath(movieId), config.TmdbApiKey, out var movie) ? Round(movie?.Average) : null;
        }

        var seriesId = TmdbId(series);
        if (seriesId is null || episode.ParentIndexNumber is not { } season || episode.IndexNumber is not { } number)
        {
            return null;
        }

        if (!_tmdb.TryGet(TmdbClient.EpisodePath(seriesId, season, number), config.TmdbApiKey, out var rating))
        {
            return null;
        }

        // Too few votes on the episode: the series' score says more.
        if (config.EpisodeMinVotes > 0 && (rating is null || rating.Votes < config.EpisodeMinVotes))
        {
            return _tmdb.TryGet(TmdbClient.SeriesPath(seriesId), config.TmdbApiKey, out var seriesRating)
                ? Round(seriesRating?.Average) ?? Round(rating?.Average)
                : Round(rating?.Average);
        }

        return Round(rating?.Average);
    }

    private (string? Poster, string? Backdrop) ResolveImages(BaseItem item, PluginConfiguration config, ISet<Guid> imageIds)
    {
        var candidates = new List<(BaseItem? Owner, ImageType Type)>();
        BaseItem backdropOwner = item;

        if (item is Episode episode)
        {
            var series = episode.Series;
            var season = episode.Season;
            if (config.PreferSeasonPosters)
            {
                candidates.Add((season, ImageType.Primary));
            }

            candidates.Add((series, ImageType.Primary));
            if (!config.PreferSeasonPosters)
            {
                candidates.Add((season, ImageType.Primary));
            }

            candidates.Add((series, ImageType.Thumb));
            candidates.Add((series, ImageType.Backdrop));
            candidates.Add((episode, ImageType.Primary));
            if (series is not null && series.GetImageInfo(ImageType.Backdrop, 0) is not null)
            {
                backdropOwner = series;
            }
        }
        else
        {
            candidates.Add((item, ImageType.Primary));
            candidates.Add((item, ImageType.Thumb));
            candidates.Add((item, ImageType.Backdrop));
        }

        string? poster = null;
        foreach (var (owner, type) in candidates)
        {
            var info = owner?.GetImageInfo(type, 0);
            if (owner is null || info is null || !info.IsLocalFile)
            {
                continue;
            }

            imageIds.Add(owner.Id);
            poster = ImageUrl("poster", owner, type, info);
            break;
        }

        string? backdrop = null;
        var backdropInfo = backdropOwner.GetImageInfo(ImageType.Backdrop, 0);
        if (backdropInfo is { IsLocalFile: true })
        {
            imageIds.Add(backdropOwner.Id);
            backdrop = ImageUrl("backdrop", backdropOwner, ImageType.Backdrop, backdropInfo);
        }

        return (poster, backdrop);
    }

    /// <summary>Clear logo or clear art for the title: the series' for episodes, the item's otherwise.</summary>
    private (string Url, ImageType Type)? ResolveTitleArt(BaseItem item, PluginConfiguration config, ISet<Guid> imageIds)
    {
        if (config.TitleStyle == TitleStyle.Text)
        {
            return null;
        }

        var owners = item is Episode episode ? new BaseItem?[] { episode.Series, episode.Season } : new BaseItem?[] { item };
        var order = config.TitleStyle == TitleStyle.ClearArt ? ArtFirst : LogoFirst;
        foreach (var type in order)
        {
            foreach (var owner in owners)
            {
                var info = owner?.GetImageInfo(type, 0);
                if (owner is null || info is null || !info.IsLocalFile)
                {
                    continue;
                }

                imageIds.Add(owner.Id);
                return (ImageUrl("poster", owner, type, info), type);
            }
        }

        return null;
    }

    /// <summary>fanart.tv's images for the series (episodes, by TVDB id) or the movie (TMDB, then IMDb id), once fetched.</summary>
    private FanartSet? Fanart(BaseItem item, Episode? episode, PluginConfiguration config)
    {
        if (!config.UseFanart || string.IsNullOrWhiteSpace(config.FanartApiKey) || !(config.FanartPosters || config.FanartTitleArt))
        {
            return null;
        }

        string? path = null;
        if (episode is not null)
        {
            path = ProviderId(episode.Series, TvdbKey) is { } tvdb ? FanartClient.SeriesPath(tvdb) : null;
        }
        else if (item.GetBaseItemKind() == BaseItemKind.Movie)
        {
            path = (ProviderId(item, TmdbKey) ?? ProviderId(item, ImdbKey)) is { } id ? FanartClient.MoviePath(id) : null;
        }

        return path is not null && _fanart.TryGet(path, config.FanartApiKey, config.FanartClientKey, out var set) ? set : null;
    }

    private static string? FanartPoster(FanartSet set, Episode? episode, PluginConfiguration config)
    {
        var language = (config.FanartLanguage ?? string.Empty).Trim();
        if (episode is null)
        {
            return set.Pick(["movieposter"], language);
        }

        var seasonPoster = episode.ParentIndexNumber is { } season ? set.Pick(["seasonposter"], language, season) : null;
        return config.PreferSeasonPosters
            ? seasonPoster ?? set.Pick(["tvposter"], language)
            : set.Pick(["tvposter"], language) ?? seasonPoster;
    }

    private static (string Url, ImageType Type)? FanartTitleArt(FanartSet set, bool series, PluginConfiguration config)
    {
        var language = (config.FanartLanguage ?? string.Empty).Trim();
        string[] logos = series ? ["hdtvlogo", "clearlogo"] : ["hdmovielogo", "movielogo"];
        string[] arts = series ? ["hdclearart", "clearart"] : ["hdmovieclearart", "movieart"];
        var order = config.TitleStyle == TitleStyle.ClearArt
            ? new[] { (arts, ImageType.Art), (logos, ImageType.Logo) }
            : new[] { (logos, ImageType.Logo), (arts, ImageType.Art) };
        foreach (var (keys, type) in order)
        {
            if (set.Pick(keys, language) is { } url)
            {
                return (url, type);
            }
        }

        return null;
    }

    private static string? ProviderId(BaseItem? item, string key) =>
        item?.ProviderIds is { } ids && ids.TryGetValue(key, out var id) && !string.IsNullOrWhiteSpace(id) ? id.Trim() : null;

    private string? UserImageUrl(SessionInfo session, ISet<Guid> imageIds)
    {
        if (session.UserId == Guid.Empty || string.IsNullOrEmpty(session.UserPrimaryImageTag))
        {
            return null;
        }

        imageIds.Add(session.UserId);
        return "api/avatar/" + session.UserId.ToString("N", CultureInfo.InvariantCulture) + "?tag=" + Uri.EscapeDataString(session.UserPrimaryImageTag);
    }

    private string ImageUrl(string route, BaseItem owner, ImageType type, ItemImageInfo info)
    {
        string tag;
        try
        {
            tag = _imageProcessor.GetImageCacheTag(owner, info);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Marquee: no cache tag for {Item}", owner.Id);
            tag = info.DateModified.Ticks.ToString("x", CultureInfo.InvariantCulture);
        }

        var id = owner.Id.ToString("N", CultureInfo.InvariantCulture);
        return route == "backdrop"
            ? $"api/backdrop/{id}?tag={Uri.EscapeDataString(tag)}"
            : $"api/poster/{id}?type={type}&tag={Uri.EscapeDataString(tag)}";
    }
}
