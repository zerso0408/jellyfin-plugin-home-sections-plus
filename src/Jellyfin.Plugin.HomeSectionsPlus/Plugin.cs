using System.Globalization;
using Jellyfin.Plugin.HomeSectionsPlus.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.HomeSectionsPlus;

/// <summary>
/// Home Sections Plus: extra sections for the "Home Screen Sections" (HSS) plugin, split into
/// modules that can be switched on and off individually:
/// <list type="bullet">
///   <item>Streamystats recommendations (movies / series)</item>
///   <item>Recently added, per hand-picked library</item>
///   <item>Seasonal sections: the content of a collection, shown only during a calendar window</item>
/// </list>
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    // Section ids are used by HSS' web client verbatim as CSS class selectors, so they must be
    // valid CSS identifiers (start with a letter). The Streamystats and Recently Added ids are the
    // same ones the old standalone plugins used, so HSS keeps their enabled state and order.

    /// <summary>Section id of the Streamystats movie section (unchanged from the old plugin).</summary>
    public const string StreamystatsMovieSectionId = "streamystats-movies";

    /// <summary>Section id of the Streamystats series section (unchanged from the old plugin).</summary>
    public const string StreamystatsSeriesSectionId = "streamystats-series";

    /// <summary>Prefix of the per-library recently added section ids (unchanged from the old plugin).</summary>
    public const string RecentlyAddedSectionIdPrefix = "rap-";

    /// <summary>Section id of the "recently played" section.</summary>
    public const string RecentlyPlayedSectionId = "hsp-recently-played";

    /// <summary>Prefix of the seasonal section ids.</summary>
    public const string SeasonSectionIdPrefix = "hsp-season-";

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>Gets the singleton instance. Used by the HSS-instantiated results classes.</summary>
    public static Plugin? Instance { get; private set; }

    /// <summary>Gets the current configuration, or defaults when the plugin is not loaded yet.</summary>
    public static PluginConfiguration Config => Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public override string Name => "Home Sections Plus";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("e3048654-6cd3-45d8-81d2-14c304f8e606");

    /// <inheritdoc />
    public override string Description =>
        "Extra Home Screen Sections: Streamystats recommendations, recently added per library and "
        + "seasonal sections (e.g. Christmas, Easter) driven by a calendar.";

    /// <summary>Builds the section id for a library's recently added section.</summary>
    public static string RecentlyAddedSectionIdFor(Guid libraryId) =>
        RecentlyAddedSectionIdPrefix + libraryId.ToString("N", CultureInfo.InvariantCulture);

    /// <summary>Builds the section id for a season.</summary>
    public static string SeasonSectionIdFor(string seasonId) => SeasonSectionIdPrefix + seasonId;

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = Name,
            EmbeddedResourcePath = string.Format(
                CultureInfo.InvariantCulture,
                "{0}.Configuration.configPage.html",
                GetType().Namespace)
        };
    }
}
