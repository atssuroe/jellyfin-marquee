using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.Marquee.Selection;

/// <summary>The server-wide filters from the config page: which users, devices and media types may appear at all.</summary>
public sealed class EligibilityRules
{
    private readonly HashSet<string> _users;
    private readonly HashSet<string> _devices;

    public EligibilityRules(
        string? allowedUsers,
        string? allowedDevices,
        int ignorePausedAfterMinutes,
        bool showMovies,
        bool showEpisodes,
        bool showVideos,
        bool showAllMediaTypes)
    {
        _users = SplitList(allowedUsers);
        _devices = SplitList(allowedDevices);
        IgnorePausedAfter = ignorePausedAfterMinutes > 0 ? TimeSpan.FromMinutes(ignorePausedAfterMinutes) : null;
        ShowMovies = showMovies;
        ShowEpisodes = showEpisodes;
        ShowVideos = showVideos;
        ShowAllMediaTypes = showAllMediaTypes;
    }

    public TimeSpan? IgnorePausedAfter { get; }

    public bool ShowMovies { get; }

    public bool ShowEpisodes { get; }

    public bool ShowVideos { get; }

    public bool ShowAllMediaTypes { get; }

    /// <summary>True when the session may appear on any display at <paramref name="now"/>.</summary>
    public bool IsEligible(SessionSnapshot session, DateTime now)
    {
        if (!IsCategoryShown(session.Category))
        {
            return false;
        }

        if (_users.Count > 0 && (session.UserName is null || !_users.Contains(session.UserName)))
        {
            return false;
        }

        if (_devices.Count > 0
            && !(session.DeviceName is not null && _devices.Contains(session.DeviceName))
            && !(session.Client is not null && _devices.Contains(session.Client))
            && !(session.DeviceId is not null && _devices.Contains(session.DeviceId)))
        {
            return false;
        }

        if (IgnorePausedAfter is { } limit && session.IsPaused && session.PausedSince is { } since && now - since > limit)
        {
            return false;
        }

        return true;
    }

    /// <summary>True when items of <paramref name="category"/> are shown.</summary>
    public bool IsCategoryShown(MediaCategory category) => ShowAllMediaTypes || category switch
    {
        MediaCategory.Movie => ShowMovies,
        MediaCategory.Episode => ShowEpisodes,
        MediaCategory.Video => ShowVideos,
        _ => false,
    };

    private static HashSet<string> SplitList(string? list) =>
        (list ?? string.Empty)
            .Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
