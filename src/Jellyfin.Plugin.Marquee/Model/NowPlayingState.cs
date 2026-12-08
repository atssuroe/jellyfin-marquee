using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.Marquee.Model;

/// <summary>
/// The whole of what a display is told: only the fields in the design bible, never session IPs, device ids or tokens.
/// Image URLs are relative to the page (<c>/Marquee/</c>) so they follow Jellyfin's base URL.
/// </summary>
public sealed record NowPlayingState
{
    /// <summary>playing, paused or intermission. (connecting and error are the page's own.)</summary>
    public string State { get; init; } = "intermission";

    public string? Server { get; init; }

    /// <summary>The uploaded server logo, shown in place of the server name when set.</summary>
    public string? ServerLogoUrl { get; init; }

    public string? User { get; init; }

    /// <summary>The user's profile picture, when the watcher style asks for one and the user has one.</summary>
    public string? UserImageUrl { get; init; }

    /// <summary>False when only the picture should show (the name is still sent, for alt text).</summary>
    public bool ShowUserName { get; init; } = true;

    /// <summary>Jellyfin's item kind: Movie, Episode, Video, ...</summary>
    public string? Type { get; init; }

    /// <summary>Identifies the played item, so the page can tell a new title from an update.</summary>
    public string? ItemKey { get; init; }

    /// <summary>The series for episodes, else the item: the same group means "next episode, same poster".</summary>
    public string? GroupKey { get; init; }

    public string? Title { get; init; }

    /// <summary>Clear logo or clear art drawn in place of the title text, when the title style asks for one. <see cref="Title"/> stays the alt text.</summary>
    public string? TitleArtUrl { get; init; }

    /// <summary>Logo or Art: which kind <see cref="TitleArtUrl"/> is.</summary>
    public string? TitleArtType { get; init; }

    public int? Year { get; init; }

    public int? Season { get; init; }

    public int? Episode { get; init; }

    public int? EpisodeEnd { get; init; }

    public string? EpisodeTitle { get; init; }

    public int? RuntimeMinutes { get; init; }

    public int? PositionMinutes { get; init; }

    /// <summary>Played fraction, 0-1, rounded to half a percent so progress reports do not flood displays.</summary>
    public double? Progress { get; init; }

    public double? TmdbScore { get; init; }

    public string? PosterUrl { get; init; }

    public string? BackdropUrl { get; init; }

    /// <summary>Recently added titles, for the "Coming Soon" Intermission.</summary>
    public IReadOnlyList<ComingSoonItem>? ComingSoon { get; init; }

    public DateTime? UpdatedAt { get; init; }

    /// <summary>The JSON options every Marquee response uses.</summary>
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}

/// <summary>One poster in the "Coming Soon" rotation.</summary>
/// <param name="Title">The movie or series name.</param>
/// <param name="Year">Its production year.</param>
/// <param name="PosterUrl">Its poster, relative to the page.</param>
public sealed record ComingSoonItem(string Title, int? Year, string PosterUrl);
