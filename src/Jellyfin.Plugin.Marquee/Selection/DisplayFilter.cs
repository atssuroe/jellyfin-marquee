using System;

namespace Jellyfin.Plugin.Marquee.Selection;

/// <summary>
/// The per-display pinning from the page URL (<c>?user=</c>, <c>?device=</c>). Each distinct filter is its own display
/// channel with its own pinned session.
/// </summary>
public sealed record DisplayFilter
{
    public static readonly DisplayFilter None = new(null, null);

    public DisplayFilter(string? user, string? device)
    {
        User = Normalize(user);
        Device = Normalize(device);
    }

    /// <summary>Gets the user name to lock to, if any.</summary>
    public string? User { get; }

    /// <summary>Gets the device name, client name or device id to lock to, if any.</summary>
    public string? Device { get; }

    /// <summary>Gets a key that names this filter.</summary>
    public string Key => (User ?? string.Empty) + "|" + (Device ?? string.Empty);

    /// <summary>True when the session passes this display's filter.</summary>
    public bool Matches(SessionSnapshot session)
    {
        if (User is not null && !string.Equals(User, session.UserName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (Device is not null
            && !string.Equals(Device, session.DeviceName, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(Device, session.Client, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(Device, session.DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > 128 ? trimmed[..128] : trimmed;
    }
}
