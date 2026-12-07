using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Marquee.Services;

/// <summary>A TMDB rating.</summary>
/// <param name="Average">vote_average, 0-10.</param>
/// <param name="Votes">vote_count.</param>
public sealed record TmdbRating(double Average, int Votes);

/// <summary>
/// The optional TMDB score lookup. Never blocks a state update: <see cref="TryGet"/> answers from a 24 h cache and
/// starts a background fetch on a miss, raising <see cref="RatingArrived"/> when it lands.
/// </summary>
public sealed class TmdbClient
{
    private static readonly TimeSpan HitLifetime = TimeSpan.FromHours(24);
    private static readonly TimeSpan FailureLifetime = TimeSpan.FromHours(1);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<TmdbClient> _logger;
    private readonly ConcurrentDictionary<string, (TmdbRating? Rating, DateTime Expires)> _cache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _inFlight = new(StringComparer.Ordinal);

    public TmdbClient(IHttpClientFactory httpClientFactory, ILogger<TmdbClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>Raised when a lookup finishes, so displays can be refreshed.</summary>
    public event EventHandler? RatingArrived;

    /// <summary>Path for a movie's details.</summary>
    public static string MoviePath(string tmdbId) => "movie/" + Uri.EscapeDataString(tmdbId);

    /// <summary>Path for a series' details.</summary>
    public static string SeriesPath(string tmdbId) => "tv/" + Uri.EscapeDataString(tmdbId);

    /// <summary>Path for one episode, by the series' TMDB id and the season and episode numbers.</summary>
    public static string EpisodePath(string seriesTmdbId, int season, int episode) =>
        FormattableString.Invariant($"tv/{Uri.EscapeDataString(seriesTmdbId)}/season/{season}/episode/{episode}");

    /// <summary>
    /// Returns true with the cached rating (which may be null: TMDB has none) or false after starting a fetch.
    /// </summary>
    public bool TryGet(string path, string apiKey, out TmdbRating? rating)
    {
        if (_cache.TryGetValue(path, out var hit) && hit.Expires > DateTime.UtcNow)
        {
            rating = hit.Rating;
            return true;
        }

        rating = null;
        if (!string.IsNullOrWhiteSpace(apiKey) && _inFlight.TryAdd(path, 0))
        {
            _ = FetchAsync(path, apiKey.Trim());
        }

        return false;
    }

    private async Task FetchAsync(string path, string apiKey)
    {
        TmdbRating? rating = null;
        var lifetime = HitLifetime;
        try
        {
            // A v4 "API read access token" is a JWT and goes in a header; a v3 key goes in the query string.
            var isBearer = apiKey.StartsWith("eyJ", StringComparison.Ordinal);
            var url = "https://api.themoviedb.org/3/" + path + (isBearer ? string.Empty : "?api_key=" + Uri.EscapeDataString(apiKey));
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (isBearer)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }

            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var client = _httpClientFactory.CreateClient("Default");
            using var response = await client.SendAsync(request, cts.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                rating = null;
            }
            else if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Marquee: TMDB answered {Status} for {Path}", (int)response.StatusCode, path);
                lifetime = FailureLifetime;
            }
            else
            {
                await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token).ConfigureAwait(false);
                rating = Parse(doc.RootElement);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning("Marquee: TMDB lookup for {Path} failed: {Message}", path, ex.Message);
            lifetime = FailureLifetime;
        }
        finally
        {
            _inFlight.TryRemove(path, out _);
        }

        _cache[path] = (rating, DateTime.UtcNow + lifetime);
        RatingArrived?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Reads vote_average and vote_count; a title nobody has voted on has no score.</summary>
    internal static TmdbRating? Parse(JsonElement root)
    {
        if (!root.TryGetProperty("vote_average", out var avg) || avg.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        var votes = root.TryGetProperty("vote_count", out var count) && count.ValueKind == JsonValueKind.Number ? count.GetInt32() : 0;
        var average = avg.GetDouble();
        return average <= 0 || votes <= 0 ? null : new TmdbRating(average, votes);
    }
}
