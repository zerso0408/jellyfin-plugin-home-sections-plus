using Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.HomeSectionsPlus.Configuration;

/// <summary>
/// Plugin configuration. Persisted by Jellyfin as XML under
/// <c>&lt;config&gt;/plugins/configurations/Jellyfin.Plugin.HomeSectionsPlus.xml</c>.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    // ---------------------------------------------------------------- General

    /// <summary>
    /// Gets or sets a value indicating whether this plugin's sections are switched on for every
    /// user in Home Screen Sections: a row in HSS' section table, enabled, "Allow User Override"
    /// off. Without that, a user who ever saved their own home settings never gets new sections.
    /// </summary>
    public bool ForceSectionsForAllUsers { get; set; } = true;

    // ---------------------------------------------------------------- Streamystats

    /// <summary>Gets or sets a value indicating whether the Streamystats module is on.</summary>
    public bool StreamystatsEnabled { get; set; }

    /// <summary>Gets or sets the Streamystats base URL, e.g. <c>http://localhost:3000</c>.</summary>
    public string StreamystatsUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a Jellyfin access token of an administrator, sent to Streamystats as
    /// <c>Authorization: MediaBrowser Token="..."</c>. Secret: never logged.
    /// </summary>
    public string StreamystatsAdminToken { get; set; } = string.Empty;

    /// <summary>Gets or sets how many items to request per section (1-100).</summary>
    public int StreamystatsLimit { get; set; } = 20;

    /// <summary>Gets or sets the Streamystats <c>range</c> parameter.</summary>
    public string StreamystatsRange { get; set; } = "all";

    /// <summary>Gets or sets the cache TTL in seconds for the per-user list. 0 disables caching.</summary>
    public int StreamystatsCacheTtlSeconds { get; set; } = 600;

    /// <summary>Gets or sets a value indicating whether to append the match score to card titles.</summary>
    public bool StreamystatsShowMatchPercentage { get; set; }

    /// <summary>Gets or sets a value indicating whether fully watched items are dropped.</summary>
    public bool StreamystatsHideWatched { get; set; }

    /// <summary>Gets or sets a value indicating whether the movie section is registered.</summary>
    public bool StreamystatsMovieSectionEnabled { get; set; } = true;

    /// <summary>Gets or sets the movie section title.</summary>
    public string StreamystatsMovieSectionTitle { get; set; } = "Empfohlene Filme";

    /// <summary>Gets or sets a value indicating whether the series section is registered.</summary>
    public bool StreamystatsSeriesSectionEnabled { get; set; } = true;

    /// <summary>Gets or sets the series section title.</summary>
    public string StreamystatsSeriesSectionTitle { get; set; } = "Empfohlene Serien";

    // ---------------------------------------------------------------- Recently added

    /// <summary>Gets or sets a value indicating whether the recently added module is on.</summary>
    public bool RecentlyAddedEnabled { get; set; }

    /// <summary>Gets or sets the ids (<c>Guid.ToString("N")</c>) of the libraries that get a section.</summary>
    public string[] RecentlyAddedLibraryIds { get; set; } = Array.Empty<string>();

    /// <summary>Gets or sets the section title format; <c>{0}</c> is the library name.</summary>
    public string RecentlyAddedTitleFormat { get; set; } = "Zuletzt hinzugefügt in {0}";

    /// <summary>Gets or sets how many items each library section shows (1-500). The home screen loads long rows page by page while scrolling..</summary>
    public int RecentlyAddedItemsPerLibrary { get; set; } = 16;

    /// <summary>Gets or sets a value indicating whether fully watched items are dropped.</summary>
    public bool RecentlyAddedHideWatched { get; set; }

    /// <summary>Gets or sets a value indicating whether new episodes are shown as their series.</summary>
    public bool RecentlyAddedGroupEpisodesAsSeries { get; set; }

    // ---------------------------------------------------------------- Recently played

    /// <summary>Gets or sets a value indicating whether the "recently played" module is on.</summary>
    public bool RecentlyPlayedEnabled { get; set; }

    /// <summary>Gets or sets the section title.</summary>
    public string RecentlyPlayedTitle { get; set; } = "Zuletzt gesehen";

    /// <summary>Gets or sets how many cards the section shows (1-100).</summary>
    public int RecentlyPlayedLimit { get; set; } = 16;

    /// <summary>Gets or sets a value indicating whether movies are included.</summary>
    public bool RecentlyPlayedShowMovies { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether series are included (one card per series).</summary>
    public bool RecentlyPlayedShowSeries { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether started but unfinished items count as played.</summary>
    public bool RecentlyPlayedIncludeInProgress { get; set; } = true;

    // ---------------------------------------------------------------- Seasonal

    /// <summary>Gets or sets a value indicating whether the seasonal module is on.</summary>
    public bool SeasonalEnabled { get; set; }

    /// <summary>
    /// Gets or sets the configured seasons. Defaults to the built-in German presets. This is an
    /// array on purpose: Jellyfin's XmlSerializer appends to a pre-filled List instead of
    /// replacing it, which would duplicate the presets on every load.
    /// </summary>
    public SeasonConfig[] Seasons { get; set; } = SeasonPresets.CreateDefaults();
}
