using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.Marquee.Selection;

/// <summary>
/// Picks the one session a display shows, so it never flickers between viewers: the most recently started session is
/// chosen and then kept (pinned) until it stops, after which the next most recent takes over.
/// </summary>
public sealed class SessionSelector
{
    private readonly Dictionary<string, string> _pins = new(StringComparer.Ordinal);

    /// <summary>Selects the session to show on the display with <paramref name="filter"/>, or null for none.</summary>
    public SessionSnapshot? Select(DisplayFilter filter, IReadOnlyList<SessionSnapshot> eligible)
    {
        var candidates = eligible.Where(filter.Matches).ToList();

        if (_pins.TryGetValue(filter.Key, out var pinnedId))
        {
            var pinned = candidates.FirstOrDefault(s => s.SessionId == pinnedId);
            if (pinned is not null)
            {
                return pinned;
            }
        }

        var pick = candidates
            .OrderByDescending(s => s.StartedAt)
            .ThenBy(s => s.SessionId, StringComparer.Ordinal)
            .FirstOrDefault();

        if (pick is null)
        {
            _pins.Remove(filter.Key);
        }
        else
        {
            _pins[filter.Key] = pick.SessionId;
        }

        return pick;
    }

    /// <summary>Forgets the pin of a display that is no longer open.</summary>
    public void Forget(DisplayFilter filter) => _pins.Remove(filter.Key);
}
