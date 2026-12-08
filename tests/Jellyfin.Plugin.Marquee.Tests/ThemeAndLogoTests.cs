using System;
using System.Linq;
using Jellyfin.Plugin.Marquee.Configuration;
using Jellyfin.Plugin.Marquee.Services;
using Xunit;

namespace Jellyfin.Plugin.Marquee.Tests;

public class ThemeAndLogoTests
{
    [Theory]
    [InlineData("#112233", "#112233")]
    [InlineData("#abcdef", "#ABCDEF")]
    [InlineData(" #00ff00 ", "#00FF00")]
    [InlineData("red", "#8E1B1F")]
    [InlineData("#123", "#8E1B1F")]
    [InlineData("#112233;background:url(x)", "#8E1B1F")]
    [InlineData("", "#8E1B1F")]
    [InlineData(null, "#8E1B1F")]
    public void OnlyHexColoursReachThePage(string? value, string expected)
    {
        Assert.Equal(expected, ThemeColors.Valid(value, "curtain"));
    }

    [Fact]
    public void PageGetsEveryColourKey()
    {
        var colors = new ThemeColors { Curtain = "#003366", BulbOn = "not a colour" }.ToPage();
        Assert.Equal(ThemeColors.Defaults.Keys.OrderBy(k => k), colors.Keys.OrderBy(k => k));
        Assert.Equal("#003366", colors["curtain"]);
        Assert.Equal(ThemeColors.Defaults["bulbOn"], colors["bulbOn"]);
    }

    [Fact]
    public void DefaultsMatchTheDesignPalette()
    {
        var colors = new ThemeColors().ToPage();
        Assert.Equal("#5A0F14", colors["background"]);
        Assert.Equal("#8E1B1F", colors["plate"]);
        Assert.Equal("#D4A437", colors["trim"]);
        Assert.Equal("#FFF3C4", colors["bulbOn"]);
    }

    [Fact]
    public void LogoFormatsAreRecognisedByTheirBytes()
    {
        Assert.Equal(".png", ServerLogoStore.Sniff([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0])?.Extension);
        Assert.Equal(".jpg", ServerLogoStore.Sniff([0xFF, 0xD8, 0xFF, 0xE0])?.Extension);
        Assert.Equal(".gif", ServerLogoStore.Sniff("GIF89a"u8.ToArray())?.Extension);
        Assert.Equal(".webp", ServerLogoStore.Sniff("RIFF\0\0\0\0WEBPVP8 "u8.ToArray())?.Extension);
    }

    [Fact]
    public void SvgAndOtherFilesAreRefused()
    {
        Assert.Null(ServerLogoStore.Sniff("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray()));
        Assert.Null(ServerLogoStore.Sniff("<!DOCTYPE html>"u8.ToArray()));
        Assert.Null(ServerLogoStore.Sniff([]));
        Assert.False(new ServerLogoStore().Save("<svg/>"u8.ToArray()));
        Assert.False(new ServerLogoStore().Save(new byte[ServerLogoStore.MaxBytes + 1]));
    }

    [Fact]
    public void SavingAndRemovingALogo()
    {
        var store = new ServerLogoStore();
        var changes = 0;
        store.Changed += (_, _) => changes++;
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };

        Assert.True(store.Save(png));
        Assert.Equal("image/png", store.Current?.MimeType);
        Assert.StartsWith("api/server-logo?v=", store.Url, StringComparison.Ordinal);

        store.Delete();
        Assert.Null(store.Current);
        Assert.Null(store.Url);
        Assert.Equal(2, changes);
    }
}
