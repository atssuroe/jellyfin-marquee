using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Marquee.Services;

/// <summary>One fanart.tv image.</summary>
/// <param name="Url">Full-size image URL.</param>
/// <param name="Lang">Language code; empty when the image has no text ("00").</param>
/// <param name="Likes">fanart.tv likes.</param>
/// <param name="Season">Season number as fanart.tv writes it ("1", "0", "all"), or empty.</param>
public sealed record FanartImage(string Url, string Lang, int Likes, string Season);

/// <summary>The images fanart.tv has for one series or movie, by list name (tvposter, hdtvlogo, ...).</summary>
public sealed class FanartSet
{
    public FanartSet(IReadOnlyDictionary<string, IReadOnlyList<FanartImage>> lists) => Lists = lists;

    /// <summary>Gets the image lists by fanart.tv's key.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<FanartImage>> Lists { get; }

    /// <summary>
    /// The best image from the first list (in <paramref name="keys"/> order) that has one: the preferred language,
    /// then English, then no text, then any; most liked first. With <paramref name="season"/>, only that season's.
    /// </summary>
    public string? Pick(IEnumerable<string> keys, string language, int? season = null)
    {
        var seasonText = season?.ToString(CultureInfo.InvariantCulture);
        foreach (var key in keys)
        {
            if (!Lists.TryGetValue(key, out var list))
            {
                continue;
            }

            var best = list
                .Where(i => seasonText is null || string.Equals(i.Season, seasonText, StringComparison.Ordinal))
                .OrderBy(i => LanguageRank(i.Lang, language))
                .ThenByDescending(i => i.Likes)
                .FirstOrDefault();
            if (best is not null)
            {
                return best.Url;
            }
        }

        return null;
    }

    private static int LanguageRank(string lang, string preferred)
    {
        if (preferred.Length > 0 && string.Equals(lang, preferred, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        return lang.Length == 0 ? 2 : 3;
    }
}

/// <summary>
/// Optional fanart.tv artwork. Like <see cref="TmdbClient"/> it never blocks a state update: <see cref="TryGet"/>
/// answers from a 24 h cache and starts a background fetch on a miss, raising <see cref="ArtworkArrived"/> when it
/// lands. Chosen images are handed to the page as opaque tokens and downloaded once into the plugin's data folder,
/// so the display never talks to fanart.tv and the API key never leaves the server.
/// </summary>
public sealed class FanartClient
{
    /// <summary>Largest image accepted from fanart.tv.</summary>
    internal const int MaxImageBytes = 20 * 1024 * 1024;

    private const int MaxCachedFiles = 300;
    private const string ApiBase = "https://webservice.fanart.tv/v3.2/";

    private static readonly TimeSpan HitLifetime = TimeSpan.FromHours(24);
    private static readonly TimeSpan FailureLifetime = TimeSpan.FromHours(1);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<FanartClient> _logger;
    private readonly ConcurrentDictionary<string, (FanartSet? Set, DateTime Expires)> _cache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _inFlight = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _tokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Lazy<Task<(string Path, string MimeType)?>>> _downloads = new(StringComparer.Ordinal);

    public FanartClient(IHttpClientFactory httpClientFactory, ILogger<FanartClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>Raised when a lookup finishes, so displays can be refreshed.</summary>
    public event EventHandler? ArtworkArrived;

    /// <summary>Path for a series, by its TVDB id.</summary>
    public static string SeriesPath(string tvdbId) => "tv/" + Uri.EscapeDataString(tvdbId);

    /// <summary>Path for a movie, by its TMDB or IMDb id.</summary>
    public static string MoviePath(string id) => "movies/" + Uri.EscapeDataString(id);

    private static string CacheFolder =>
        Path.Combine(
            Plugin.Instance?.DataFolderPath is { Length: > 0 } data ? data : Path.Combine(Path.GetTempPath(), "jellyfin-marquee"),
            "fanart-cache");

    /// <summary>
    /// Returns true with the cached set (which may be null: fanart.tv has nothing) or false after starting a fetch.
    /// </summary>
    public bool TryGet(string path, string apiKey, string clientKey, out FanartSet? set)
    {
        if (_cache.TryGetValue(path, out var hit) && hit.Expires > DateTime.UtcNow)
        {
            set = hit.Set;
            return true;
        }

        set = null;
        if (!string.IsNullOrWhiteSpace(apiKey) && _inFlight.TryAdd(path, 0))
        {
            _ = FetchAsync(path, apiKey.Trim(), clientKey?.Trim() ?? string.Empty);
        }

        return false;
    }

    /// <summary>The page-relative URL for a fanart.tv image; only images handed out here are ever served.</summary>
    public string ImageUrl(string imageUrl)
    {
        var token = Token(imageUrl);
        _tokens[token] = imageUrl;
        return "api/fanart/" + token;
    }

    /// <summary>The cached file for a token handed out by <see cref="ImageUrl"/>, downloading it the first time.</summary>
    public Task<(string Path, string MimeType)?> GetImageAsync(string token)
    {
        if (!_tokens.TryGetValue(token, out var url))
        {
            return Task.FromResult<(string, string)?>(null);
        }

        var cached = FindCached(token);
        if (cached is not null)
        {
            return Task.FromResult(cached);
        }

        var lazy = _downloads.GetOrAdd(token, t => new Lazy<Task<(string Path, string MimeType)?>>(() => DownloadAsync(t, url)));
        return lazy.Value;
    }

    /// <summary>A stable, URL-safe name for an image URL.</summary>
    internal static string Token(string url) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..32].ToLowerInvariant();

    /// <summary>Reads the image lists of a fanart.tv answer.</summary>
    internal static FanartSet Parse(JsonElement root)
    {
        var lists = new Dictionary<string, IReadOnlyList<FanartImage>>(StringComparer.Ordinal);
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new FanartSet(lists);
        }

        foreach (var property in root.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var images = new List<FanartImage>();
            foreach (var entry in property.Value.EnumerateArray())
            {
                var url = Text(entry, "url");
                if (!IsFanartUrl(url))
                {
                    continue;
                }

                var lang = Text(entry, "lang");
                var likes = int.TryParse(Text(entry, "likes"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
                images.Add(new FanartImage(Https(url), lang == "00" ? string.Empty : lang, likes, Text(entry, "season")));
            }

            if (images.Count > 0)
            {
                lists[property.Name] = images;
            }
        }

        return new FanartSet(lists);
    }

    /// <summary>Only images on fanart.tv's own hosts are fetched.</summary>
    internal static bool IsFanartUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && (uri.Host.Equals("fanart.tv", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".fanart.tv", StringComparison.OrdinalIgnoreCase));

    private static string Https(string url) =>
        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "https://" + url[7..] : url;

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            _ => string.Empty,
        } : string.Empty;

    private static (string Path, string MimeType)? FindCached(string token)
    {
        foreach (var (extension, mime) in new[] { (".png", "image/png"), (".jpg", "image/jpeg"), (".webp", "image/webp"), (".gif", "image/gif") })
        {
            var path = Path.Combine(CacheFolder, token + extension);
            if (File.Exists(path))
            {
                return (path, mime);
            }
        }

        return null;
    }

    private async Task FetchAsync(string path, string apiKey, string clientKey)
    {
        FanartSet? set = null;
        var lifetime = HitLifetime;
        try
        {
            var url = ApiBase + path + "?api_key=" + Uri.EscapeDataString(apiKey)
                + (clientKey.Length > 0 ? "&client_key=" + Uri.EscapeDataString(clientKey) : string.Empty);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var client = _httpClientFactory.CreateClient("Default");
            using var response = await client.GetAsync(new Uri(url), cts.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                set = null;
            }
            else if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Marquee: fanart.tv answered {Status} for {Path}", (int)response.StatusCode, path);
                lifetime = FailureLifetime;
            }
            else
            {
                await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token).ConfigureAwait(false);
                set = Parse(doc.RootElement);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning("Marquee: fanart.tv lookup for {Path} failed: {Message}", path, ex.Message);
            lifetime = FailureLifetime;
        }
        finally
        {
            _inFlight.TryRemove(path, out _);
        }

        _cache[path] = (set, DateTime.UtcNow + lifetime);
        ArtworkArrived?.Invoke(this, EventArgs.Empty);
    }

    private async Task<(string Path, string MimeType)?> DownloadAsync(string token, string url)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var client = _httpClientFactory.CreateClient("Default");
            using var response = await client.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxImageBytes)
            {
                _logger.LogWarning("Marquee: fanart.tv image {Url} answered {Status}", url, (int)response.StatusCode);
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cts.Token).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxImageBytes)
                {
                    _logger.LogWarning("Marquee: fanart.tv image {Url} is too large", url);
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            var bytes = buffer.ToArray();
            if (ServerLogoStore.Sniff(bytes) is not { } kind)
            {
                _logger.LogWarning("Marquee: fanart.tv image {Url} is not a PNG, JPEG, GIF or WebP", url);
                return null;
            }

            Directory.CreateDirectory(CacheFolder);
            var path = Path.Combine(CacheFolder, token + kind.Extension);
            var temp = path + ".tmp";
            await File.WriteAllBytesAsync(temp, bytes, cts.Token).ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);
            Prune();
            return (path, kind.MimeType);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Marquee: fanart.tv image {Url} could not be downloaded: {Message}", url, ex.Message);
            return null;
        }
        finally
        {
            // A failed download may be retried by the next request; a finished one is found on disk.
            _downloads.TryRemove(token, out _);
        }
    }

    /// <summary>Keeps the cache to the most recent <see cref="MaxCachedFiles"/> images.</summary>
    private void Prune()
    {
        try
        {
            var files = new DirectoryInfo(CacheFolder).GetFiles()
                .Where(f => !f.Name.EndsWith(".tmp", StringComparison.Ordinal))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(MaxCachedFiles);
            foreach (var file in files)
            {
                file.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Marquee: could not prune the fanart.tv cache");
        }
    }
}
