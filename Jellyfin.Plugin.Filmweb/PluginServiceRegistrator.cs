using Jellyfin.Plugin.Filmweb.Providers;
using Jellyfin.Plugin.Filmweb.Ratings;
using Jellyfin.Plugin.Filmweb.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Filmweb;

/// <summary>
/// Registers plugin services with Jellyfin's dependency container.
/// </summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<FilmwebClient>();
        serviceCollection.AddSingleton<RatingsCache>();
        serviceCollection.AddSingleton<RatingsService>();
        serviceCollection.AddSingleton<EpisodeRatingsService>();
        serviceCollection.AddHostedService<WebTransformHost>();
    }
}
