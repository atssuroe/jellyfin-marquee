using System;
using System.Collections.Generic;
using System.Globalization;
using Jellyfin.Plugin.Marquee.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Marquee;

/// <summary>
/// Marquee: a "Now Showing" display for whatever is playing on this server, served under /Marquee/.
/// </summary>
public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>The plugin's fixed id. Jellyfin keys the plugin's settings on it: never change it.</summary>
    public static readonly Guid PluginId = Guid.Parse("40eecfe2-f783-4e6d-bb0a-4d35a23eddfd");

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;

        // A display key is only useful if it exists before anyone turns the requirement on.
        if (string.IsNullOrWhiteSpace(Configuration.DisplayKey))
        {
            Configuration.DisplayKey = DisplayKey.Generate();
            SaveConfiguration();
        }
    }

    /// <summary>Gets the running instance, set when Jellyfin loads the plugin.</summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Marquee";

    /// <inheritdoc />
    public override Guid Id => PluginId;

    /// <inheritdoc />
    public override string Description =>
        "A Now Showing display: the poster of whatever is playing, framed like a theater marquee with chasing bulbs. Open /Marquee/ on a tablet, TV browser or portrait hallway TV.";

    /// <summary>Gets the plugin version as text, for the page and the health endpoint.</summary>
    public static string VersionText =>
        typeof(Plugin).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = Name,
            DisplayName = "Marquee",
            EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace),
        };
    }
}
