using System;

namespace Jellyfin.Plugin.Marquee.Selection;

/// <summary>The kinds of media Marquee tells apart.</summary>
public enum MediaCategory
{
    Movie,
    Episode,
    Video,
    Other,
}

/// <summary>
/// One playing session, copied out of Jellyfin's <c>SessionInfo</c> so the selection rules can be tested without a server.
/// </summary>
/// <param name="SessionId">Jellyfin's session id.</param>
/// <param name="UserName">The signed-in user.</param>
/// <param name="DeviceName">The device's display name.</param>
/// <param name="Client">The client app's name.</param>
/// <param name="DeviceId">The device id (matched, never shown).</param>
/// <param name="ItemId">The item being played.</param>
/// <param name="Category">What kind of item it is.</param>
/// <param name="IsPaused">Whether playback is paused.</param>
/// <param name="PausedSince">When it was paused, if it is.</param>
/// <param name="StartedAt">When this session started playing this item.</param>
public sealed record SessionSnapshot(
    string SessionId,
    string? UserName,
    string? DeviceName,
    string? Client,
    string? DeviceId,
    Guid ItemId,
    MediaCategory Category,
    bool IsPaused,
    DateTime? PausedSince,
    DateTime StartedAt);
