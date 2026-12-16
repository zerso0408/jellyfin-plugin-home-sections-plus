using Jellyfin.Plugin.HomeSectionsPlus.Modules.Streamystats;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;

/// <summary>
/// Registers all configured sections with Home Screen Sections at startup (retrying with backoff,
/// since HSS may load after this plugin) and again every time the configuration is saved, so new
/// seasons or libraries show up without a restart.
///
/// HSS has no way to remove a section. A section that was switched off therefore stays known to
/// HSS until the next restart, but its results method checks the current configuration and returns
/// nothing, so it does not appear on the home screen.
/// </summary>
public sealed class SectionRegistrationHostedService : BackgroundService
{
    private const int MaxAttempts = 30;

    private readonly HssBridge _bridge;
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<SectionRegistrationHostedService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SectionRegistrationHostedService"/> class.
    /// </summary>
    public SectionRegistrationHostedService(
        HssBridge bridge,
        ILibraryManager libraryManager,
        ILogger<SectionRegistrationHostedService> logger)
    {
        _bridge = bridge;
        _libraryManager = libraryManager;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (Plugin.Instance is not null)
        {
            Plugin.Instance.ConfigurationChanged += OnConfigurationChanged;
        }

        var delay = TimeSpan.FromSeconds(3);
        var maxDelay = TimeSpan.FromSeconds(30);

        for (int attempt = 1; attempt <= MaxAttempts && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                if (_bridge.TryConnect())
                {
                    RegisterAll();
                    return;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "HomeSectionsPlus: registration attempt {Attempt}/{Max} threw.", attempt, MaxAttempts);
            }

            try
            {
                await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromSeconds(Math.Min(maxDelay.TotalSeconds, delay.TotalSeconds * 2));
        }

        if (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "HomeSectionsPlus: 'Home Screen Sections' was not found after {Max} attempts. No sections were registered. "
                + "Make sure Home Screen Sections is installed and enabled, then restart Jellyfin.",
                MaxAttempts);
        }
    }

    /// <inheritdoc />
    public override Task StopAsync(CancellationToken cancellationToken)
    {
        if (Plugin.Instance is not null)
        {
            Plugin.Instance.ConfigurationChanged -= OnConfigurationChanged;
        }

        return base.StopAsync(cancellationToken);
    }

    private void OnConfigurationChanged(object? sender, BasePluginConfiguration e)
    {
        // Our only cache: Streamystats recommendations per user. Seasonal and recently added
        // sections read the current config and library on every request anyway.
        StreamystatsClient.ClearCache();
        _logger.LogInformation("HomeSectionsPlus: configuration saved, cache cleared.");

        try
        {
            if (_bridge.IsConnected)
            {
                RegisterAll();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "HomeSectionsPlus: re-registering sections after a config change failed.");
        }
    }

    private void RegisterAll()
    {
        var config = Plugin.Config;
        IReadOnlyList<SectionDefinition> sections = SectionCatalog.Build(config, _libraryManager);
        var previous = _bridge.RegisteredIds.ToHashSet(StringComparer.Ordinal);

        _bridge.Register(sections, config.ForceSectionsForAllUsers);

        if (_bridge.HasNativeApi)
        {
            // HSS sets new sections up once, clears its own caches, and can remove sections:
            // drop the ones that are no longer configured.
            _bridge.Unregister(previous.Except(sections.Select(s => s.Id)));
            return;
        }

        // Older HSS: edit its settings ourselves and clear its cache.
        if (config.ForceSectionsForAllUsers)
        {
            _bridge.EnableForAllUsers(sections.Select(s => s.Id).ToArray());
        }

        // HSS caches each user's section list; without this, lists built before the registration
        // above (or before a config change) keep showing the old set.
        _bridge.InvalidateHssCache();
    }
}
