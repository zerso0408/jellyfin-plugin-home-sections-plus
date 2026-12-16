using System.Globalization;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.HomeSectionsPlus.Configuration;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.RecentlyAdded;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.RecentlyPlayed;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.Streamystats;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;

/// <summary>Works out which sections the current configuration asks for.</summary>
public static partial class SectionCatalog
{
    /// <summary>Builds the list of sections to register for <paramref name="config"/>.</summary>
    public static IReadOnlyList<SectionDefinition> Build(PluginConfiguration config, ILibraryManager libraryManager)
    {
        var sections = new List<SectionDefinition>();

        if (config.StreamystatsEnabled)
        {
            if (config.StreamystatsMovieSectionEnabled)
            {
                sections.Add(new SectionDefinition(
                    Plugin.StreamystatsMovieSectionId,
                    TitleOr(config.StreamystatsMovieSectionTitle, "Empfohlene Filme"),
                    StreamystatsSection.MovieAdditionalData,
                    typeof(StreamystatsSection)));
            }

            if (config.StreamystatsSeriesSectionEnabled)
            {
                sections.Add(new SectionDefinition(
                    Plugin.StreamystatsSeriesSectionId,
                    TitleOr(config.StreamystatsSeriesSectionTitle, "Empfohlene Serien"),
                    StreamystatsSection.SeriesAdditionalData,
                    typeof(StreamystatsSection)));
            }
        }

        if (config.RecentlyAddedEnabled)
        {
            foreach (string rawId in config.RecentlyAddedLibraryIds.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Guid.TryParse(rawId, out Guid libraryId) || libraryManager.GetItemById(libraryId) is not BaseItem library)
                {
                    continue;
                }

                sections.Add(new SectionDefinition(
                    Plugin.RecentlyAddedSectionIdFor(libraryId),
                    FormatTitle(config.RecentlyAddedTitleFormat, library.Name ?? libraryId.ToString("N")),
                    libraryId.ToString("N", CultureInfo.InvariantCulture),
                    typeof(RecentlyAddedSection)));
            }
        }

        if (config.RecentlyPlayedEnabled)
        {
            sections.Add(new SectionDefinition(
                Plugin.RecentlyPlayedSectionId,
                TitleOr(config.RecentlyPlayedTitle, "Zuletzt gesehen"),
                "recently-played",
                typeof(RecentlyPlayedSection)));
        }

        if (config.SeasonalEnabled)
        {
            foreach (SeasonConfig season in config.Seasons.Where(s => s.Enabled && IsValidSeasonId(s.Id)).DistinctBy(s => s.Id))
            {
                sections.Add(new SectionDefinition(
                    Plugin.SeasonSectionIdFor(season.Id),
                    TitleOr(season.Title, season.Id),
                    season.Id,
                    typeof(SeasonalSection)));
            }
        }

        return sections;
    }

    /// <summary>Season ids end up in a CSS class name: letters, digits and dashes, starting with a letter.</summary>
    public static bool IsValidSeasonId(string? id) => id is not null && SeasonIdRegex().IsMatch(id);

    private static string TitleOr(string? title, string fallback) =>
        string.IsNullOrWhiteSpace(title) ? fallback : title.Trim();

    private static string FormatTitle(string? format, string libraryName)
    {
        try
        {
            return string.Format(CultureInfo.InvariantCulture, TitleOr(format, "Zuletzt hinzugefügt in {0}"), libraryName);
        }
        catch (FormatException)
        {
            return string.Format(CultureInfo.InvariantCulture, "Zuletzt hinzugefügt in {0}", libraryName);
        }
    }

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9-]{0,63}$")]
    private static partial Regex SeasonIdRegex();
}
