using System;
using System.Linq;
using System.Text.Json;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Marquee.Configuration;
using Jellyfin.Plugin.Marquee.Model;
using Jellyfin.Plugin.Marquee.Selection;
using Jellyfin.Plugin.Marquee.Services;
using Xunit;

namespace Jellyfin.Plugin.Marquee.Tests;

public class ServiceTests
{
    [Theory]
    [InlineData(28_200_000_000L, 47)]      // 47 min
    [InlineData(82_800_000_000L, 138)]     // 2 h 18 min
    [InlineData(299_999_999L, null)]       // under half a minute: no chip
    [InlineData(-5L, null)]
    public void RuntimeTicksBecomeMinutes(long ticks, int? minutes)
    {
        Assert.Equal(minutes, StateBuilder.TicksToMinutes(ticks));
    }

    [Fact]
    public void PositionMayBeZeroMinutes()
    {
        Assert.Equal(0, StateBuilder.TicksToMinutes(10_000_000L, allowZero: true));
        Assert.Null(StateBuilder.TicksToMinutes(null, allowZero: true));
    }

    [Theory]
    [InlineData(0L, 100L, 0.0)]
    [InlineData(50L, 100L, 0.5)]
    [InlineData(333L, 1000L, 0.335)]
    [InlineData(200L, 100L, 1.0)]
    public void ProgressIsClampedAndRoundedToHalfAPercent(long position, long runtime, double expected)
    {
        Assert.Equal(expected, StateBuilder.Progress(position, runtime)!.Value, 3);
    }

    [Fact]
    public void ProgressNeedsARuntime()
    {
        Assert.Null(StateBuilder.Progress(10, 0));
        Assert.Null(StateBuilder.Progress(null, 100));
    }

    [Theory]
    [InlineData(BaseItemKind.Movie, MediaCategory.Movie)]
    [InlineData(BaseItemKind.Episode, MediaCategory.Episode)]
    [InlineData(BaseItemKind.Video, MediaCategory.Video)]
    [InlineData(BaseItemKind.MusicVideo, MediaCategory.Video)]
    [InlineData(BaseItemKind.Audio, MediaCategory.Other)]
    [InlineData(BaseItemKind.TvChannel, MediaCategory.Other)]
    [InlineData(BaseItemKind.Book, MediaCategory.Other)]
    public void ItemKindsMapToCategories(BaseItemKind kind, MediaCategory expected)
    {
        Assert.Equal(expected, SessionWatcher.Categorize(kind));
    }

    [Theory]
    [InlineData("{\"vote_average\":8.4,\"vote_count\":1200}", 8.4, 1200)]
    [InlineData("{\"vote_average\":0,\"vote_count\":0}", null, null)]
    [InlineData("{\"vote_average\":7.1}", null, null)]
    [InlineData("{\"id\":1}", null, null)]
    public void TmdbRatingsAreParsed(string json, double? average, int? votes)
    {
        using var doc = JsonDocument.Parse(json);
        var rating = TmdbClient.Parse(doc.RootElement);
        Assert.Equal(average, rating?.Average);
        Assert.Equal(votes, rating?.Votes);
    }

    [Fact]
    public void TmdbPathsAreBuiltFromIds()
    {
        Assert.Equal("movie/603", TmdbClient.MoviePath("603"));
        Assert.Equal("tv/1396", TmdbClient.SeriesPath("1396"));
        Assert.Equal("tv/1396/season/5/episode/14", TmdbClient.EpisodePath("1396", 5, 14));
    }

    [Fact]
    public void DisplayKeyIsOnlyCheckedWhenRequired()
    {
        Assert.True(DisplayKey.IsAllowed(false, "abc", null));
        Assert.True(DisplayKey.IsAllowed(true, "abc", "abc"));
        Assert.False(DisplayKey.IsAllowed(true, "abc", "abd"));
        Assert.False(DisplayKey.IsAllowed(true, "abc", null));
        Assert.False(DisplayKey.IsAllowed(true, string.Empty, string.Empty));
    }

    [Fact]
    public void GeneratedKeysAreSixteenTypeableCharacters()
    {
        var keys = Enumerable.Range(0, 50).Select(_ => DisplayKey.Generate()).ToList();
        Assert.All(keys, k => Assert.Matches("^[a-hjkmnp-z2-9]{16}$", k));
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void StateJsonHasTheDocumentedShape()
    {
        var state = new NowPlayingState
        {
            State = "playing",
            Server = "Basement-Jellyfin",
            User = "Alex",
            Type = "Episode",
            Title = "Series name",
            Season = 2,
            Episode = 5,
            EpisodeTitle = "Episode name",
            RuntimeMinutes = 47,
            PositionMinutes = 12,
            TmdbScore = 8.4,
            PosterUrl = "api/poster/abc123?type=Primary&tag=f00d",
        };

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(state, NowPlayingState.JsonOptions));
        var root = doc.RootElement;
        foreach (var name in new[] { "state", "server", "user", "type", "title", "season", "episode", "episodeEnd", "episodeTitle", "runtimeMinutes", "positionMinutes", "tmdbScore", "posterUrl", "backdropUrl", "updatedAt" })
        {
            Assert.True(root.TryGetProperty(name, out _), "missing " + name);
        }

        Assert.Equal(JsonValueKind.Null, root.GetProperty("episodeEnd").ValueKind);
        Assert.Equal(8.4, root.GetProperty("tmdbScore").GetDouble());
    }

    [Fact]
    public void EveryPageAssetIsEmbedded()
    {
        var names = typeof(Plugin).Assembly.GetManifestResourceNames();
        foreach (var expected in new[]
        {
            "Jellyfin.Plugin.Marquee.Configuration.configPage.html",
            "Jellyfin.Plugin.Marquee.Web.index.html",
            "Jellyfin.Plugin.Marquee.Web.marquee.css",
            "Jellyfin.Plugin.Marquee.Web.icon.png",
            "Jellyfin.Plugin.Marquee.Web.marquee.js",
            "Jellyfin.Plugin.Marquee.Web.fonts.limelight-400.woff2",
            "Jellyfin.Plugin.Marquee.Web.fonts.playfair-700.woff2",
            "Jellyfin.Plugin.Marquee.Web.fonts.playfair-400-italic.woff2",
            "Jellyfin.Plugin.Marquee.Web.fonts.oswald-400.woff2",
            "Jellyfin.Plugin.Marquee.Web.fonts.oswald-500.woff2",
        })
        {
            Assert.Contains(expected, names);
        }
    }

    [Fact]
    public void ThePageHasItsPlaceholders()
    {
        using var stream = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.Marquee.Web.index.html")!;
        using var reader = new System.IO.StreamReader(stream);
        var html = reader.ReadToEnd();
        Assert.Contains("__CONFIG__", html, StringComparison.Ordinal);
        Assert.Contains("__VERSION__", html, StringComparison.Ordinal);
        Assert.Contains("aria-live=\"polite\"", html, StringComparison.Ordinal);
    }
}
