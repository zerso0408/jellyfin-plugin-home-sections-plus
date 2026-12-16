using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.HomeSectionsPlus.Configuration;
using Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.RecentlyPlayed;

/// <summary>
/// "Zuletzt gesehen": what the user played most recently, newest first. Episodes are shown as
/// their series, one card per series, positioned by the series' most recently played episode.
/// Never throws: any failure yields an empty (hidden) section.
/// </summary>
public sealed class RecentlyPlayedSection
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;
    private readonly IDtoService _dtoService;
    private readonly ILogger<RecentlyPlayedSection> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecentlyPlayedSection"/> class.
    /// Only core Jellyfin services are injected so instantiation from the HSS service provider cannot fail.
    /// </summary>
    public RecentlyPlayedSection(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IUserDataManager userDataManager,
        IDtoService dtoService,
        ILoggerFactory loggerFactory)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
        _dtoService = dtoService;
        _logger = loggerFactory.CreateLogger<RecentlyPlayedSection>();
    }

    /// <summary>Entry point invoked by HSS. Never throws.</summary>
    public QueryResult<BaseItemDto> GetResults(SectionPayload payload)
    {
        try
        {
            PluginConfiguration config = Plugin.Config;
            if (!config.RecentlyPlayedEnabled || payload.UserId == Guid.Empty)
            {
                return Empty();
            }

            User? user = _userManager.GetUserById(payload.UserId);
            if (user is null)
            {
                return Empty();
            }

            var kinds = new List<BaseItemKind>();
            if (config.RecentlyPlayedShowMovies)
            {
                kinds.Add(BaseItemKind.Movie);
            }

            if (config.RecentlyPlayedShowSeries)
            {
                kinds.Add(BaseItemKind.Episode);
            }

            if (kinds.Count == 0)
            {
                return Empty();
            }

            int limit = Math.Clamp(config.RecentlyPlayedLimit, 1, 100);

            // Several episodes collapse into one series card, so fetch generously.
            int fetch = Math.Min(limit * 8, 400);

            // Finished items, plus (optionally) ones the user started but did not finish.
            IEnumerable<BaseItem> candidates = Query(user, kinds, fetch, isPlayed: true, isResumable: null);
            if (config.RecentlyPlayedIncludeInProgress)
            {
                candidates = candidates.Concat(Query(user, kinds, fetch, isPlayed: null, isResumable: true));
            }

            // Sort by the real last-played date from the user data; the query's sort only narrows the set.
            var played = candidates
                .DistinctBy(i => i.Id)
                .Select(i => (Item: i, Played: _userDataManager.GetUserData(user, i)?.LastPlayedDate))
                .Where(x => x.Played is not null)
                .OrderByDescending(x => x.Played)
                .ToList();

            var cards = new List<BaseItem>(limit);
            var seenSeries = new HashSet<Guid>();

            foreach ((BaseItem item, _) in played)
            {
                if (cards.Count >= limit)
                {
                    break;
                }

                if (item is Episode episode)
                {
                    if (episode.SeriesId == Guid.Empty || !seenSeries.Add(episode.SeriesId))
                    {
                        continue;
                    }

                    if (_libraryManager.GetItemById(episode.SeriesId) is Series series)
                    {
                        cards.Add(series);
                    }

                    continue;
                }

                cards.Add(item);
            }

            if (cards.Count == 0)
            {
                return Empty();
            }

            var dtoOptions = new DtoOptions
            {
                Fields = new[] { ItemFields.PrimaryImageAspectRatio, ItemFields.MediaSourceCount },
                ImageTypeLimit = 1,
                ImageTypes = new[] { ImageType.Primary, ImageType.Thumb, ImageType.Backdrop }
            };

            IReadOnlyList<BaseItemDto> dtos = _dtoService.GetBaseItemDtos(cards, dtoOptions, user);

            // GetBaseItemDtos does not guarantee input order; restore "most recent first".
            var byId = dtos.GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First());
            BaseItemDto[] ordered = cards
                .Select(c => byId.GetValueOrDefault(c.Id))
                .Where(d => d is not null)
                .Select(d => d!)
                .ToArray();

            return new QueryResult<BaseItemDto>(0, ordered.Length, ordered);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HomeSectionsPlus/RecentlyPlayed: unexpected failure; returning empty section.");
            return Empty();
        }
    }

    private IReadOnlyList<BaseItem> Query(User user, List<BaseItemKind> kinds, int limit, bool? isPlayed, bool? isResumable) =>
        _libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = kinds.ToArray(),
            Recursive = true,
            IsPlayed = isPlayed,
            IsResumable = isResumable,
            IsMissing = false,
            OrderBy = new[] { (ItemSortBy.DatePlayed, SortOrder.Descending) },
            Limit = limit,
            DtoOptions = new DtoOptions(false)
        });

    private static QueryResult<BaseItemDto> Empty() => new(0, 0, Array.Empty<BaseItemDto>());
}
