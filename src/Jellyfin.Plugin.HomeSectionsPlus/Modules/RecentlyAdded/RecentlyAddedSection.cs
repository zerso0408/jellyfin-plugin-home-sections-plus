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

namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.RecentlyAdded;

/// <summary>
/// Results provider invoked by Home Screen Sections (by reflection, from HSS' own service provider) —
/// one registered instance per library the admin picked. Equivalent to HSS' built-in "Recently Added
/// In Library" section but scoped to a single, admin-chosen library instead of every library.
///
/// HSS does not catch exceptions thrown here, so this method must never throw: any failure yields
/// an empty <see cref="QueryResult{BaseItemDto}"/>.
/// </summary>
public sealed class RecentlyAddedSection
{
    /// <summary>
    /// Containers that group media the user already has elsewhere on the home screen (collections have
    /// their own section, playlists their own view) and are not themselves newly added media. BaseItemKind
    /// names one concrete type each, so excluding Folder does not cover BoxSet or Playlist - without
    /// listing them a freshly touched collection takes a card away from a real new movie.
    /// </summary>
    private static readonly BaseItemKind[] s_containerKinds =
    {
        BaseItemKind.Folder,
        BaseItemKind.BoxSet,
        BaseItemKind.Playlist,
        BaseItemKind.PlaylistsFolder,
        BaseItemKind.ManualPlaylistsFolder,
        BaseItemKind.CollectionFolder,
        BaseItemKind.UserView
    };

    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IDtoService _dtoService;
    private readonly ILogger<RecentlyAddedSection> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecentlyAddedSection"/> class.
    /// Only core Jellyfin services are injected so instantiation from the HSS service provider
    /// cannot fail.
    /// </summary>
    public RecentlyAddedSection(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IDtoService dtoService,
        ILoggerFactory loggerFactory)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _dtoService = dtoService;
        _logger = loggerFactory.CreateLogger<RecentlyAddedSection>();
    }

    /// <summary>
    /// Entry point invoked by HSS. Never throws.
    /// </summary>
    public QueryResult<BaseItemDto> GetResults(SectionPayload payload)
    {
        try
        {
            if (payload.UserId == Guid.Empty || !Guid.TryParse(payload.AdditionalData, out Guid libraryId))
            {
                _logger.LogWarning(
                    "HomeSectionsPlus/RecentlyAdded: invalid payload (userId={UserId}, libraryId={LibraryId}); returning empty section.",
                    payload.UserId,
                    payload.AdditionalData);
                return Empty();
            }

            // A section stays registered with HSS until the next restart, so honour the current
            // config: module switched off or library unticked means an empty (hidden) section.
            PluginConfiguration config = Plugin.Config;
            if (!config.RecentlyAddedEnabled
                || !config.RecentlyAddedLibraryIds.Any(id => Guid.TryParse(id, out Guid g) && g == libraryId))
            {
                return Empty();
            }

            User? user = _userManager.GetUserById(payload.UserId);
            if (user is null)
            {
                _logger.LogWarning("HomeSectionsPlus/RecentlyAdded: unknown user {UserId}; returning empty section.", payload.UserId);
                return Empty();
            }

            // Only libraries the requesting user actually has access to are returned here, so this
            // both resolves the library and enforces per-user library permissions in one call.
            Folder? library = _libraryManager.GetUserRootFolder()
                .GetChildren(user, true)
                .OfType<Folder>()
                .FirstOrDefault(f => f.Id == libraryId);

            if (library is null)
            {
                _logger.LogInformation(
                    "HomeSectionsPlus/RecentlyAdded: library {LibraryId} not found or not accessible to user {UserId}.",
                    libraryId,
                    payload.UserId);
                return Empty();
            }

            int limit = Math.Clamp(config.RecentlyAddedItemsPerLibrary, 1, 500);

            var dtoOptions = new DtoOptions
            {
                Fields = new[]
                {
                    ItemFields.PrimaryImageAspectRatio,
                    ItemFields.DateCreated
                },
                ImageTypeLimit = 1,
                ImageTypes = new[] { ImageType.Primary, ImageType.Thumb, ImageType.Backdrop }
            };

            // Items are read page by page (newest first) until the row has `limit` cards. A fixed
            // fetch size is not enough when episodes are grouped as series: one big season pack
            // (hundreds of episodes added at once) would fill the whole batch and collapse to a
            // single card. The scan cap only bounds the worst case (a huge library import).
            bool group = config.RecentlyAddedGroupEpisodesAsSeries;
            int pageSize = group ? Math.Max(limit * 5, 200) : Math.Min(limit * 2, 100);
            const int MaxScannedItems = 20000;

            var ordered = new List<BaseItem>(limit);
            var seenSeriesIds = new HashSet<Guid>();
            int startIndex = 0;

            while (ordered.Count < limit && startIndex < MaxScannedItems)
            {
                IReadOnlyList<BaseItem> page = library.GetItems(new InternalItemsQuery(user)
                {
                    ExcludeItemTypes = s_containerKinds,

                    // Without this, a movie that belongs to a collection is REPLACED by that collection -
                    // so a brand new movie never shows up as itself, and once its collection has already
                    // been seen (or sorts too far back by its own date) it drops out of the row entirely.
                    // That is why the home screen row used to differ from the library's own "Latest" row.
                    CollapseBoxSetItems = false,

                    MediaTypes = new[] { MediaType.Video, MediaType.Audio },
                    DtoOptions = dtoOptions,
                    IsPlayed = config.RecentlyAddedHideWatched ? false : null,
                    OrderBy = new[] { (ItemSortBy.DateCreated, SortOrder.Descending) },
                    StartIndex = startIndex,
                    Limit = pageSize,
                    IsMissing = false,
                    Recursive = true,
                    ParentId = library.Id
                }).Items;

                if (page.Count == 0)
                {
                    break;
                }

                startIndex += page.Count;

                // The query filter above is the primary defence; this is the safety net, because a
                // container slipping through would silently take a card away from a real new item.
                IEnumerable<BaseItem> candidates = page.Where(x => !s_containerKinds.Contains(x.GetBaseItemKind()));
                if (group)
                {
                    candidates = CollapseEpisodesToSeries(candidates, seenSeriesIds);
                }

                ordered.AddRange(candidates.Take(limit - ordered.Count));

                if (page.Count < pageSize)
                {
                    break; // last page
                }
            }

            if (ordered.Count == 0)
            {
                return Empty();
            }

            IReadOnlyList<BaseItemDto> dtos = _dtoService.GetBaseItemDtos(ordered, dtoOptions, user);

            // GetBaseItemDtos does not guarantee input order; restore our (date-descending) order.
            var byId = dtos.GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First());
            var orderedDtos = new List<BaseItemDto>(ordered.Count);
            foreach (BaseItem item in ordered)
            {
                if (byId.TryGetValue(item.Id, out BaseItemDto? dto))
                {
                    orderedDtos.Add(dto);
                }
            }

            _logger.LogInformation(
                "HomeSectionsPlus/RecentlyAdded: library '{Library}' -> {Count} item(s) for user {UserId}.",
                library.Name,
                orderedDtos.Count,
                payload.UserId);

            return new QueryResult<BaseItemDto>(0, orderedDtos.Count, orderedDtos);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HomeSectionsPlus/RecentlyAdded: unexpected failure; returning empty section.");
            return Empty();
        }
    }

    /// <summary>
    /// Replaces every <see cref="Episode"/> with its <see cref="Series"/> (so the card shows the
    /// series cover, not the episode thumbnail), keeping only the first — i.e. newest, since
    /// <paramref name="items"/> is already date-descending — occurrence per series. Non-episode
    /// items pass through unchanged. Preserves the input's relative order. <paramref name="seenSeriesIds"/>
    /// is shared across pages so a series is never shown twice.
    /// </summary>
    private IEnumerable<BaseItem> CollapseEpisodesToSeries(IEnumerable<BaseItem> items, HashSet<Guid> seenSeriesIds)
    {
        foreach (BaseItem item in items)
        {
            if (item is Episode episode && episode.SeriesId != Guid.Empty)
            {
                if (!seenSeriesIds.Add(episode.SeriesId))
                {
                    continue;
                }

                BaseItem? series = _libraryManager.GetItemById(episode.SeriesId);
                yield return series ?? episode;
            }
            else
            {
                yield return item;
            }
        }
    }

    private static QueryResult<BaseItemDto> Empty() => new(0, 0, Array.Empty<BaseItemDto>());
}
