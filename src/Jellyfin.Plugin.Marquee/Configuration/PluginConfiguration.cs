using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Marquee.Configuration;

/// <summary>Where the score badge's number comes from.</summary>
public enum ScoreSource
{
    /// <summary>Jellyfin's community rating when the item has a TMDB id, a TMDB lookup when it is missing.</summary>
    JellyfinThenTmdb,

    /// <summary>A live TMDB lookup first; Jellyfin's rating while it loads or if TMDB has none.</summary>
    TmdbFirst,

    /// <summary>Jellyfin's community rating only; never calls TMDB.</summary>
    JellyfinOnly,
}

/// <summary>What the page shows while nothing is playing.</summary>
public enum IntermissionContent
{
    /// <summary>The closed red curtain.</summary>
    Curtain,

    /// <summary>Recently added movies and series, one poster at a time.</summary>
    ComingSoon,
}

/// <summary>How the show or movie name is drawn.</summary>
public enum TitleStyle
{
    /// <summary>The name as text, in Playfair Display.</summary>
    Text,

    /// <summary>The clear logo (transparent title treatment); clear art, then text, if there is none.</summary>
    ClearLogo,

    /// <summary>The clear art; clear logo, then text, if there is none.</summary>
    ClearArt,
}

/// <summary>How the watching user is shown.</summary>
public enum WatcherStyle
{
    /// <summary>"Watching: Alex".</summary>
    Name,

    /// <summary>The user's profile picture only (the name if they have none).</summary>
    Picture,

    /// <summary>Profile picture and name.</summary>
    PictureAndName,
}

/// <summary>Marquee's settings, edited on its dashboard page.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    // ---- Access ----

    /// <summary>Gets or sets a value indicating whether every /Marquee/ route needs <c>?key=</c>.</summary>
    public bool RequireDisplayKey { get; set; }

    /// <summary>Gets or sets the display key. Generated on first start.</summary>
    public string DisplayKey { get; set; } = string.Empty;

    // ---- Which sessions ----

    /// <summary>Gets or sets the user names to show, comma separated. Empty: everyone.</summary>
    public string AllowedUsers { get; set; } = string.Empty;

    /// <summary>Gets or sets the device names or client names to show, comma separated. Empty: all.</summary>
    public string AllowedDevices { get; set; } = string.Empty;

    /// <summary>Gets or sets the minutes after which a paused session is ignored. 0: never.</summary>
    public int IgnorePausedAfterMinutes { get; set; }

    /// <summary>Gets or sets a value indicating whether movies are shown.</summary>
    public bool ShowMovies { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether TV episodes are shown.</summary>
    public bool ShowEpisodes { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether other videos (home videos, music videos, trailers) are shown.</summary>
    public bool ShowVideos { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether music, live TV and books are shown, in the video layout.</summary>
    public bool ShowAllMediaTypes { get; set; }

    // ---- Content ----

    /// <summary>Gets or sets a value indicating whether user names are hidden.</summary>
    public bool HideUser { get; set; }

    /// <summary>Gets or sets how the show or movie name is drawn.</summary>
    public TitleStyle TitleStyle { get; set; } = TitleStyle.Text;

    /// <summary>Gets or sets how the watching user is shown.</summary>
    public WatcherStyle WatcherStyle { get; set; } = WatcherStyle.Name;

    /// <summary>Gets or sets a value indicating whether an uploaded server logo replaces the server name.</summary>
    public bool ShowServerLogo { get; set; } = true;

    /// <summary>Gets or sets the colours of the marquee's parts (see <see cref="ThemeColors"/>). Unset or invalid entries use the defaults.</summary>
    public ThemeColors Colors { get; set; } = new();

    /// <summary>Gets or sets a value indicating whether the movie year follows the title.</summary>
    public bool ShowYear { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether a thin gold progress bar sits under the poster.</summary>
    public bool ShowProgress { get; set; }

    /// <summary>Gets or sets a value indicating whether episodes use the season poster when there is one.</summary>
    public bool PreferSeasonPosters { get; set; }

    /// <summary>Gets or sets a value indicating whether the runtime chip shows the time left instead of the full runtime.</summary>
    public bool RuntimeShowsRemaining { get; set; }

    /// <summary>Gets or sets where the score comes from.</summary>
    public ScoreSource ScoreSource { get; set; } = ScoreSource.JellyfinThenTmdb;

    /// <summary>Gets or sets the TMDB API key (v3 key or v4 read token). Empty: no lookups.</summary>
    public string TmdbApiKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the TMDB vote count under which an episode shows its series' score instead. 0: always the episode's own.</summary>
    public int EpisodeMinVotes { get; set; }

    /// <summary>Gets or sets a value indicating whether posters and clear logos/art come from fanart.tv when it has them (Jellyfin's own images otherwise).</summary>
    public bool UseFanart { get; set; }

    /// <summary>Gets or sets the fanart.tv project API key. Empty: no lookups.</summary>
    public string FanartApiKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional fanart.tv personal (client) key, which gets newer images sooner.</summary>
    public string FanartClientKey { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether fanart.tv supplies the poster.</summary>
    public bool FanartPosters { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether fanart.tv supplies the clear logo and clear art.</summary>
    public bool FanartTitleArt { get; set; } = true;

    /// <summary>Gets or sets the preferred artwork language (two letters); English and text-free images come next.</summary>
    public string FanartLanguage { get; set; } = "en";

    /// <summary>Gets or sets what Intermission shows.</summary>
    public IntermissionContent IntermissionContent { get; set; } = IntermissionContent.Curtain;

    // ---- Display ----

    /// <summary>Gets or sets the default layout: auto, landscape or lobby.</summary>
    public string DefaultLayout { get; set; } = "auto";

    /// <summary>Gets or sets a value indicating whether Lobby mode shows the info board under the poster.</summary>
    public bool LobbyInfoBoard { get; set; } = true;

    /// <summary>Gets or sets the chase step, in milliseconds per bulb (60-300).</summary>
    public int BulbSpeedMs { get; set; } = 120;

    /// <summary>Gets or sets a value indicating whether the bulbs stay unlit.</summary>
    public bool BulbsOff { get; set; }

    /// <summary>Gets or sets a value indicating whether the item's backdrop, blurred, tints the background.</summary>
    public bool BlurredBackdrop { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether a 5% inset keeps everything inside an overscanning TV's picture.</summary>
    public bool SafeAreaInset { get; set; } = true;

    /// <summary>Gets or sets the minutes of Intermission after which the page dims to 20%. 0: never.</summary>
    public int DimAfterMinutes { get; set; }
}
