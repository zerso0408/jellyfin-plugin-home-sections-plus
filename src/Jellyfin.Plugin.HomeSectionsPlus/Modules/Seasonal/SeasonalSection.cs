using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;

/// <summary>
/// Results provider for one season (the season id comes in <c>AdditionalData</c>). Returns the
/// items inside the season's collection while today is within its date window, and nothing
/// otherwise — HSS' web client hides a section that has no items, so an inactive season simply
/// does not appear.
///
/// HSS does not catch exceptions thrown here, so this method never throws.
/// </summary>
public sealed class SeasonalSection
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IDtoService _dtoService;
    private readonly ILogger<SeasonalSection> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeasonalSection"/> class.
    /// Only core Jellyfin services are injected so instantiation from the HSS service provider cannot fail.
    /// </summary>
    public SeasonalSection(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IDtoService dtoService,
        ILoggerFactory loggerFactory)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _dtoService = dtoService;
        _logger = loggerFactory.CreateLogger<SeasonalSection>();
    }

    /// <summary>
    /// Entry point invoked by HSS. Never throws.
    /// Must stay the only public method of this name: HSS finds it with
    /// <c>Type.GetMethod("GetResults")</c>, which throws on an overload, and every season row then
    /// answered 500.
    /// </summary>
    public QueryResult<BaseItemDto> GetResults(SectionPayload payload) =>
        GetResultsForDate(payload, DateOnly.FromDateTime(DateTime.Now), ignoreWindow: false);

    /// <summary>
    /// Builds the section for <paramref name="date"/>. With <paramref name="ignoreWindow"/> the
    /// date window is skipped (used by the preview in the config page).
    /// </summary>
    public QueryResult<BaseItemDto> GetResultsForDate(SectionPayload payload, DateOnly date, bool ignoreWindow)
    {
        try
        {
            var config = Plugin.Config;
            if (!config.SeasonalEnabled)
            {
                return Empty();
            }

            SeasonConfig? season = config.Seasons.FirstOrDefault(s =>
                string.Equals(s.Id, payload.AdditionalData, StringComparison.OrdinalIgnoreCase));

            if (season is null || !season.Enabled)
            {
                return Empty();
            }

            if (!ignoreWindow && SeasonCalendar.ActiveWindow(season, date) is null)
            {
                return Empty();
            }

            User? user = payload.UserId == Guid.Empty ? null : _userManager.GetUserById(payload.UserId);
            if (user is null)
            {
                return Empty();
            }

            BoxSet? collection = new SeasonCollectionResolver(_libraryManager).Resolve(season);
            if (collection is null)
            {
                _logger.LogInformation("HomeSectionsPlus: season '{Season}' has no collection (set one or check the search terms).", season.Id);
                return Empty();
            }

            if (!collection.IsVisibleStandalone(user))
            {
                return Empty();
            }

            // Same call HSS' own collection sections use: linked children, filtered to what the user may see.
            List<BaseItem> items = collection.GetChildren(user, true, null)
                .Where(i => !i.IsFolder || i is MediaBrowser.Controller.Entities.TV.Series)
                .ToList();

            if (items.Count == 0)
            {
                return Empty();
            }

            var dtoOptions = new DtoOptions
            {
                Fields = new[] { ItemFields.PrimaryImageAspectRatio, ItemFields.MediaSourceCount },
                ImageTypeLimit = 1,
                ImageTypes = new[] { ImageType.Primary, ImageType.Thumb, ImageType.Backdrop }
            };

            IReadOnlyList<BaseItemDto> dtos = _dtoService.GetBaseItemDtos(items, dtoOptions, user);
            IEnumerable<BaseItemDto> result = dtos;

            if (season.HideWatched)
            {
                result = result.Where(d => d.UserData?.Played != true);
            }

            result = Sort(result, season.SortOrder, items, user.Id, date);

            BaseItemDto[] final = result.Take(Math.Clamp(season.Limit, 1, 100)).ToArray();
            return new QueryResult<BaseItemDto>(0, final.Length, final);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HomeSectionsPlus: season '{Season}' failed; returning empty section.", payload.AdditionalData);
            return Empty();
        }
    }

    private static IEnumerable<BaseItemDto> Sort(
        IEnumerable<BaseItemDto> dtos,
        string? sortOrder,
        IReadOnlyList<BaseItem> collectionOrder,
        Guid userId,
        DateOnly date)
    {
        switch (sortOrder)
        {
            case SeasonSortOrder.Newest:
                return dtos.OrderByDescending(d => d.PremiereDate ?? DateTime.MinValue);

            case SeasonSortOrder.Rating:
                return dtos.OrderByDescending(d => d.CommunityRating ?? 0);

            case SeasonSortOrder.Name:
                return dtos.OrderBy(d => d.SortName ?? d.Name, StringComparer.CurrentCultureIgnoreCase);

            case SeasonSortOrder.Collection:
                var position = new Dictionary<Guid, int>();
                for (int i = 0; i < collectionOrder.Count; i++)
                {
                    position.TryAdd(collectionOrder[i].Id, i);
                }

                return dtos.OrderBy(d => position.GetValueOrDefault(d.Id, int.MaxValue));

            default:
                // Shuffled, but the same for one user on one day, so the row doesn't jump on every reload.
                // (Guid.GetHashCode is deterministic, unlike HashCode.Combine which is seeded per process.)
                var random = new Random(userId.GetHashCode() ^ date.DayNumber);
                return dtos.OrderBy(d => d.Id).ToList().OrderBy(_ => random.Next()).ToList();
        }
    }

    private static QueryResult<BaseItemDto> Empty() => new(0, 0, Array.Empty<BaseItemDto>());
}
