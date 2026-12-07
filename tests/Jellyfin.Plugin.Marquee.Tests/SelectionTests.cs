using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Marquee.Selection;
using Xunit;

namespace Jellyfin.Plugin.Marquee.Tests;

public class SelectionTests
{
    private static readonly DateTime T0 = new(2026, 12, 7, 20, 0, 0, DateTimeKind.Utc);

    private static SessionSnapshot Session(
        string id,
        int startedMinute,
        string user = "Alex",
        string device = "LivingRoomShield",
        MediaCategory category = MediaCategory.Movie,
        bool paused = false,
        DateTime? pausedSince = null) =>
        new(id, user, device, "Jellyfin Android TV", "dev-" + id, Guid.NewGuid(), category, paused, pausedSince, T0.AddMinutes(startedMinute));

    private static EligibilityRules AllowAll() => new(string.Empty, string.Empty, 0, true, true, true, false);

    [Fact]
    public void PicksTheMostRecentlyStartedSession()
    {
        var selector = new SessionSelector();
        var pick = selector.Select(DisplayFilter.None, [Session("a", 0), Session("b", 5), Session("c", 2)]);
        Assert.Equal("b", pick?.SessionId);
    }

    [Fact]
    public void KeepsThePinnedSessionWhenANewerOneStarts()
    {
        var selector = new SessionSelector();
        var a = Session("a", 0);
        Assert.Equal("a", selector.Select(DisplayFilter.None, [a])?.SessionId);

        // b starts later, but a is still playing: no flicker.
        Assert.Equal("a", selector.Select(DisplayFilter.None, [a, Session("b", 10)])?.SessionId);
    }

    [Fact]
    public void FallsToTheNextMostRecentWhenThePinnedSessionStops()
    {
        var selector = new SessionSelector();
        var a = Session("a", 0);
        var b = Session("b", 3);
        var c = Session("c", 7);
        selector.Select(DisplayFilter.None, [a]);
        Assert.Equal("a", selector.Select(DisplayFilter.None, [a, b, c])?.SessionId);
        Assert.Equal("c", selector.Select(DisplayFilter.None, [b, c])?.SessionId);
    }

    [Fact]
    public void ReturnsNullAndForgetsThePinWhenNothingPlays()
    {
        var selector = new SessionSelector();
        selector.Select(DisplayFilter.None, [Session("a", 0)]);
        Assert.Null(selector.Select(DisplayFilter.None, []));
        Assert.Equal("b", selector.Select(DisplayFilter.None, [Session("a", 0), Session("b", 1)])?.SessionId);
    }

    [Fact]
    public void EachDisplayFilterHasItsOwnPin()
    {
        var selector = new SessionSelector();
        var theater = new DisplayFilter(null, "Theater-Shield");
        var living = Session("living", 5, device: "LivingRoomShield");
        var room = Session("theater", 1, device: "Theater-Shield");
        Assert.Equal("living", selector.Select(DisplayFilter.None, [living, room])?.SessionId);
        Assert.Equal("theater", selector.Select(theater, [living, room])?.SessionId);
    }

    [Theory]
    [InlineData("alex", null, true)]
    [InlineData("ALEX", null, true)]
    [InlineData("sam", null, false)]
    [InlineData(null, "theater-shield", true)]
    [InlineData(null, "Jellyfin Android TV", true)]
    [InlineData(null, "dev-x", true)]
    [InlineData(null, "Kitchen", false)]
    [InlineData("  ", "  ", true)]
    public void DisplayFilterMatchesUserAndDeviceCaseInsensitively(string? user, string? device, bool expected)
    {
        var session = Session("x", 0, user: "Alex", device: "Theater-Shield");
        Assert.Equal(expected, new DisplayFilter(user, device).Matches(session));
    }

    [Fact]
    public void BlankFiltersShareOneKey()
    {
        Assert.Equal(DisplayFilter.None.Key, new DisplayFilter(" ", "").Key);
        Assert.NotEqual(DisplayFilter.None.Key, new DisplayFilter("alex", null).Key);
    }

    [Fact]
    public void EligibilityFiltersUsersAndDevices()
    {
        var rules = new EligibilityRules("Alex, Sam", "Theater-Shield", 0, true, true, true, false);
        Assert.True(rules.IsEligible(Session("a", 0, user: "alex", device: "Theater-Shield"), T0));
        Assert.False(rules.IsEligible(Session("b", 0, user: "Kim", device: "Theater-Shield"), T0));
        Assert.False(rules.IsEligible(Session("c", 0, user: "Sam", device: "Kitchen"), T0));
    }

    [Fact]
    public void EligibilityIgnoresLongPausedSessions()
    {
        var rules = new EligibilityRules(null, null, 30, true, true, true, false);
        Assert.True(rules.IsEligible(Session("a", 0, paused: true, pausedSince: T0.AddMinutes(-10)), T0));
        Assert.False(rules.IsEligible(Session("b", 0, paused: true, pausedSince: T0.AddMinutes(-31)), T0));
        Assert.True(rules.IsEligible(Session("c", 0), T0));
    }

    [Theory]
    [InlineData(MediaCategory.Movie, true)]
    [InlineData(MediaCategory.Episode, true)]
    [InlineData(MediaCategory.Video, true)]
    [InlineData(MediaCategory.Other, false)]
    public void MusicAndLiveTvAreOutOfScopeByDefault(MediaCategory category, bool expected)
    {
        Assert.Equal(expected, AllowAll().IsEligible(Session("a", 0, category: category), T0));
    }

    [Fact]
    public void ShowAllMediaTypesLetsEverythingThrough()
    {
        var rules = new EligibilityRules(null, null, 0, false, false, false, true);
        Assert.True(rules.IsEligible(Session("a", 0, category: MediaCategory.Other), T0));
        Assert.True(rules.IsEligible(Session("b", 0, category: MediaCategory.Movie), T0));
    }

    [Fact]
    public void TypeSwitchesHideTheirCategory()
    {
        var rules = new EligibilityRules(null, null, 0, false, true, true, false);
        Assert.False(rules.IsEligible(Session("a", 0, category: MediaCategory.Movie), T0));
        Assert.True(rules.IsEligible(Session("b", 0, category: MediaCategory.Episode), T0));
    }
}
