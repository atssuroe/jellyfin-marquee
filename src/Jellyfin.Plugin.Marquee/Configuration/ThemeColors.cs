using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Marquee.Configuration;

/// <summary>
/// The colour of each part of the marquee, as #RRGGBB. Shades (trim bevels, curtain pleats, bulb sockets) are derived
/// from these on the page. Anything that is not a valid #RRGGBB falls back to the design's default, so a bad value can
/// never reach the stylesheet.
/// </summary>
public partial class ThemeColors
{
    /// <summary>The design bible's palette, keyed by the names the page uses.</summary>
    public static readonly IReadOnlyDictionary<string, string> Defaults = new Dictionary<string, string>
    {
        ["background"] = "#5A0F14",
        ["backgroundEdge"] = "#0E0A0A",
        ["plate"] = "#8E1B1F",
        ["plateText"] = "#D4A437",
        ["trim"] = "#D4A437",
        ["rail"] = "#2C1414",
        ["bulbOn"] = "#FFF3C4",
        ["bulbGlow"] = "#FFB547",
        ["bulbOff"] = "#4A3A26",
        ["curtain"] = "#8E1B1F",
        ["title"] = "#D4A437",
        ["text"] = "#F4EAD5",
        ["muted"] = "#B9A98A",
    };

    /// <summary>Gets or sets the background colour at the centre of the room.</summary>
    public string Background { get; set; } = Defaults["background"];

    /// <summary>Gets or sets the background colour at the edges.</summary>
    public string BackgroundEdge { get; set; } = Defaults["backgroundEdge"];

    /// <summary>Gets or sets the header plate behind "NOW SHOWING".</summary>
    public string Plate { get; set; } = Defaults["plate"];

    /// <summary>Gets or sets the "NOW SHOWING" lettering.</summary>
    public string PlateText { get; set; } = Defaults["plateText"];

    /// <summary>Gets or sets the frame trim (highlights and shadows are derived).</summary>
    public string Trim { get; set; } = Defaults["trim"];

    /// <summary>Gets or sets the band the bulbs sit in.</summary>
    public string Rail { get; set; } = Defaults["rail"];

    /// <summary>Gets or sets a lit bulb.</summary>
    public string BulbOn { get; set; } = Defaults["bulbOn"];

    /// <summary>Gets or sets the halo around lit bulbs.</summary>
    public string BulbGlow { get; set; } = Defaults["bulbGlow"];

    /// <summary>Gets or sets an unlit bulb.</summary>
    public string BulbOff { get; set; } = Defaults["bulbOff"];

    /// <summary>Gets or sets the Intermission curtains and valance.</summary>
    public string Curtain { get; set; } = Defaults["curtain"];

    /// <summary>Gets or sets the show or movie name.</summary>
    public string Title { get; set; } = Defaults["title"];

    /// <summary>Gets or sets body text: episode lines and chips.</summary>
    public string Text { get; set; } = Defaults["text"];

    /// <summary>Gets or sets secondary text: who is watching, the server, labels.</summary>
    public string Muted { get; set; } = Defaults["muted"];

    /// <summary>The colours for the page: every key present, every value a valid #RRGGBB.</summary>
    public IReadOnlyDictionary<string, string> ToPage() => new Dictionary<string, string>
    {
        ["background"] = Valid(Background, "background"),
        ["backgroundEdge"] = Valid(BackgroundEdge, "backgroundEdge"),
        ["plate"] = Valid(Plate, "plate"),
        ["plateText"] = Valid(PlateText, "plateText"),
        ["trim"] = Valid(Trim, "trim"),
        ["rail"] = Valid(Rail, "rail"),
        ["bulbOn"] = Valid(BulbOn, "bulbOn"),
        ["bulbGlow"] = Valid(BulbGlow, "bulbGlow"),
        ["bulbOff"] = Valid(BulbOff, "bulbOff"),
        ["curtain"] = Valid(Curtain, "curtain"),
        ["title"] = Valid(Title, "title"),
        ["text"] = Valid(Text, "text"),
        ["muted"] = Valid(Muted, "muted"),
    };

    /// <summary>The value if it is #RRGGBB (upper-cased), else the default for <paramref name="key"/>.</summary>
    internal static string Valid(string? value, string key) =>
        value is not null && HexColor().IsMatch(value.Trim()) ? value.Trim().ToUpperInvariant() : Defaults[key];

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();
}
