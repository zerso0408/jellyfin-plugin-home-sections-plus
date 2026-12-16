using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;

/// <summary>
/// Finds the collection (BoxSet) of a season: by its configured id, or by name via
/// <see cref="SeasonConfig.MatchTerms"/> when no id is set.
/// </summary>
public sealed class SeasonCollectionResolver
{
    // Prefixes used by acdb.tv seasonal collections; stripped so "Season: EASTER" counts as an exact match for "easter".
    private static readonly string[] s_namePrefixes = { "season:", "seasonal -", "season -", "holiday:", "saison:" };

    // Suffixes of the film-series collections Jellyfin creates from TMDb ("Star Wars Collection", "Harry Potter Filmreihe").
    private static readonly string[] s_nameSuffixes = { "- filmreihe", "filmreihe", "collection", "sammlung", "reihe" };

    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeasonCollectionResolver"/> class.
    /// </summary>
    public SeasonCollectionResolver(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <summary>Returns the season's collection, or null if none is configured or found.</summary>
    public BoxSet? Resolve(SeasonConfig season)
    {
        if (Guid.TryParse(season.CollectionId, out Guid id))
        {
            return _libraryManager.GetItemById(id) as BoxSet;
        }

        return FindByName(season.MatchTerms, AllCollections());
    }

    /// <summary>Returns every collection on the server.</summary>
    public IReadOnlyList<BoxSet> AllCollections() =>
        _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = new[] { BaseItemKind.BoxSet },
            Recursive = true
        }).OfType<BoxSet>().ToList();

    /// <summary>
    /// Picks the best collection for <paramref name="matchTerms"/> (terms separated by <c>|</c>):
    /// an exact name (ignoring acdb prefixes like "Season:" and suffixes like "Collection") wins over
    /// a partial match, an earlier term wins over a later one, and among equals the shortest name
    /// wins (so "Christmas" beats "Christmas Horror").
    /// </summary>
    public static BoxSet? FindByName(string? matchTerms, IEnumerable<BoxSet> collections)
    {
        string[] terms = (matchTerms ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .ToArray();

        if (terms.Length == 0)
        {
            return null;
        }

        BoxSet? best = null;
        int bestScore = 0;

        foreach (BoxSet collection in collections)
        {
            string name = (collection.Name ?? string.Empty).Trim().ToLowerInvariant();
            if (name.Length == 0)
            {
                continue;
            }

            string stripped = Strip(name);
            int score = 0;

            for (int i = 0; i < terms.Length; i++)
            {
                string term = terms[i];
                int quality =
                    name == term || stripped == term ? 2 :
                    name.Contains(term, StringComparison.Ordinal) ? 1 :
                    0;

                if (quality > 0)
                {
                    // Exact beats partial; within each, earlier terms beat later ones.
                    score = Math.Max(score, (quality * 1000) - i);
                }
            }

            if (score == 0)
            {
                continue;
            }

            if (score > bestScore
                || (score == bestScore && best is not null && name.Length < (best.Name ?? string.Empty).Length))
            {
                best = collection;
                bestScore = score;
            }
        }

        return best;
    }

    private static string Strip(string name)
    {
        foreach (string prefix in s_namePrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                name = name[prefix.Length..].Trim();
                break;
            }
        }

        foreach (string suffix in s_nameSuffixes)
        {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
            {
                name = name[..^suffix.Length].Trim();
                break;
            }
        }

        return name;
    }
}
