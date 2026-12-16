using Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.RecentlyAdded;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.RecentlyPlayed;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.Streamystats;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.HomeSectionsPlus;

/// <summary>
/// Registers plugin services into the Jellyfin root service provider.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddHttpClient(StreamystatsClient.HttpClientName, client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Jellyfin-Plugin-HomeSectionsPlus/1.0");
        });

        serviceCollection.AddSingleton<HssBridge>();
        serviceCollection.AddSingleton<StreamystatsClient>();

        // Results classes: HSS creates them itself via ActivatorUtilities; registered here as well so the
        // diagnostics controller can get them through normal DI.
        serviceCollection.AddTransient<StreamystatsSection>();
        serviceCollection.AddTransient<RecentlyAddedSection>();
        serviceCollection.AddTransient<RecentlyPlayedSection>();
        serviceCollection.AddTransient<SeasonalSection>();

        serviceCollection.AddHostedService<SectionRegistrationHostedService>();
    }
}
