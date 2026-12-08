using Jellyfin.Plugin.Marquee.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Marquee;

/// <summary>Registers Marquee's services with Jellyfin's container.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<TmdbClient>();
        serviceCollection.AddSingleton<FanartClient>();
        serviceCollection.AddSingleton<ServerLogoStore>();
        serviceCollection.AddSingleton<SessionWatcher>();
        serviceCollection.AddSingleton<StateBuilder>();
        serviceCollection.AddSingleton<NowPlayingService>();
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<SessionWatcher>());
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<NowPlayingService>());
    }
}
