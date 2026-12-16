using System.Globalization;
using Jellyfin.Plugin.HomeSectionsPlus.Configuration;
using Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.RecentlyAdded;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.RecentlyPlayed;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;
using Jellyfin.Plugin.HomeSectionsPlus.Modules.Streamystats;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeSectionsPlus.Api;

/// <summary>
/// Status and diagnostics for the config page and for testing sections without the home screen.
/// Administrators only.
/// </summary>
[ApiController]
[Authorize(Roles = "Administrator")]
[Route("HomeSectionsPlus")]
[Produces("application/json")]
public class HomeSectionsPlusController : ControllerBase
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IDtoService _dtoService;
    private readonly StreamystatsClient _streamystatsClient;
    private readonly IServerApplicationHost _appHost;
    private readonly ILoggerFactory _loggerFactory;
    private readonly HssBridge _bridge;
    private readonly RecentlyAddedSection _recentlyAddedSection;
    private readonly RecentlyPlayedSection _recentlyPlayedSection;
    private readonly SeasonalSection _seasonalSection;

    /// <summary>
    /// Initializes a new instance of the <see cref="HomeSectionsPlusController"/> class.
    /// </summary>
    public HomeSectionsPlusController(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IDtoService dtoService,
        StreamystatsClient streamystatsClient,
        IServerApplicationHost appHost,
        ILoggerFactory loggerFactory,
        HssBridge bridge,
        RecentlyAddedSection recentlyAddedSection,
        RecentlyPlayedSection recentlyPlayedSection,
        SeasonalSection seasonalSection)
    {
        _recentlyPlayedSection = recentlyPlayedSection;
        _libraryManager = libraryManager;
        _userManager = userManager;
        _dtoService = dtoService;
        _streamystatsClient = streamystatsClient;
        _appHost = appHost;
        _loggerFactory = loggerFactory;
        _bridge = bridge;
        _recentlyAddedSection = recentlyAddedSection;
        _seasonalSection = seasonalSection;
    }

    /// <summary>
    /// Whether HSS was found, which sections were registered, and for each configured section
    /// whether HSS would show it to <paramref name="userId"/>.
    /// </summary>
    /// <param name="userId">Optional user to check visibility for.</param>
    [HttpGet("Status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult Status([FromQuery] Guid? userId = null)
    {
        IReadOnlyList<SectionDefinition> wanted = SectionCatalog.Build(Plugin.Config, _libraryManager);
        var visibility = _bridge
            .GetVisibility(userId ?? Guid.Empty, wanted.Select(s => s.Id))
            .ToDictionary(v => v.Id, StringComparer.Ordinal);

        return Ok(new
        {
            homeScreenSectionsFound = _bridge.IsConnected,
            nativeApi = _bridge.HasNativeApi,
            registeredSectionIds = _bridge.RegisteredIds,
            configuredSections = wanted.Select(s =>
            {
                visibility.TryGetValue(s.Id, out SectionVisibility? v);
                return new
                {
                    id = s.Id,
                    title = s.DisplayText,
                    inAdminTable = v?.InAdminTable,
                    adminEnabled = v?.AdminEnabled,
                    allowUserOverride = v?.AllowUserOverride,
                    enabledForUser = v?.EnabledForUser
                };
            })
        });
    }

    /// <summary>The built-in season presets.</summary>
    [HttpGet("Seasonal/Presets")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IEnumerable<SeasonConfig>> GetSeasonPresets() => Ok(SeasonPresets.All());

    /// <summary>
    /// For every configured season: its current or next date window, whether it runs on
    /// <paramref name="date"/> and which collection it resolves to.
    /// </summary>
    /// <param name="date">Day to evaluate (yyyy-MM-dd). Defaults to today (server time).</param>
    [HttpGet("Seasonal/Status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult SeasonalStatus([FromQuery] string? date = null)
    {
        DateOnly day = DateOnly.FromDateTime(DateTime.Now);
        if (!string.IsNullOrWhiteSpace(date)
            && !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return BadRequest(new { error = "date must be yyyy-MM-dd" });
        }

        PluginConfiguration config = Plugin.Config;
        var resolver = new SeasonCollectionResolver(_libraryManager);
        IReadOnlyList<BoxSet> collections = resolver.AllCollections();

        return Ok(new
        {
            date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            moduleEnabled = config.SeasonalEnabled,
            easter = SeasonCalendar.EasterSunday(day.Year).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            firstAdvent = SeasonCalendar.FirstAdvent(day.Year).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            mothersDay = SeasonCalendar.GermanMothersDay(day.Year).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            seasons = config.Seasons.Select(s =>
            {
                SeasonWindow? window = SeasonCalendar.CurrentOrNextWindow(s, day);
                BoxSet? collection = Guid.TryParse(s.CollectionId, out Guid id)
                    ? _libraryManager.GetItemById(id) as BoxSet
                    : SeasonCollectionResolver.FindByName(s.MatchTerms, collections);

                return new
                {
                    id = s.Id,
                    title = s.Title,
                    enabled = s.Enabled,
                    validId = SectionCatalog.IsValidSeasonId(s.Id),
                    sectionId = Plugin.SeasonSectionIdFor(s.Id),
                    activeOnDate = window?.Contains(day) ?? false,
                    windowStart = window?.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    windowEnd = window?.End.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    collectionId = collection?.Id.ToString("N", CultureInfo.InvariantCulture),
                    collectionName = collection?.Name,
                    collectionFromSearch = collection is not null && !Guid.TryParse(s.CollectionId, out _)
                };
            })
        });
    }

    /// <summary>Runs one season's section for a user, optionally ignoring its date window.</summary>
    /// <param name="seasonId">Season id.</param>
    /// <param name="userId">User to build the section for.</param>
    /// <param name="ignoreWindow">When true, show the content even outside the season's dates.</param>
    [HttpGet("Seasonal/Preview")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult SeasonalPreview([FromQuery] string seasonId, [FromQuery] Guid userId, [FromQuery] bool ignoreWindow = true)
    {
        if (string.IsNullOrWhiteSpace(seasonId) || userId == Guid.Empty)
        {
            return BadRequest(new { error = "seasonId and userId are required" });
        }

        var result = _seasonalSection.GetResultsForDate(
            new SectionPayload { UserId = userId, AdditionalData = seasonId },
            DateOnly.FromDateTime(DateTime.Now),
            ignoreWindow);

        return Ok(new
        {
            seasonId,
            count = result.TotalRecordCount,
            items = result.Items.Select(i => new { id = i.Id, name = i.Name, type = i.Type, year = i.ProductionYear })
        });
    }

    /// <summary>Fetches Streamystats recommendations for a user and shows how they resolve.</summary>
    /// <param name="userId">Jellyfin user id.</param>
    /// <param name="type">"Movie" (default), "Series" or "all".</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("Streamystats/Debug")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> StreamystatsDebug(
        [FromQuery] Guid userId,
        [FromQuery] string type = "Movie",
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || _userManager.GetUserById(userId) is null)
        {
            return BadRequest(new { error = "a valid userId is required" });
        }

        string normalizedType = StreamystatsSection.NormalizeType(type);
        StreamystatsResult result = await _streamystatsClient
            .GetRecommendationsAsync(userId, normalizedType, _appHost.SystemId, cancellationToken)
            .ConfigureAwait(false);

        PluginConfiguration config = Plugin.Config;
        var resolver = new RecommendationResolver(
            _libraryManager,
            _userManager,
            _dtoService,
            _loggerFactory.CreateLogger<RecommendationResolver>());
        ResolveOutcome outcome = resolver.Resolve(
            userId,
            result.Recommendations,
            config.StreamystatsShowMatchPercentage,
            config.StreamystatsHideWatched);

        return Ok(new
        {
            userId,
            type = normalizedType,
            requestUri = result.RequestUri,
            success = result.Success,
            statusCode = result.StatusCode,
            error = result.Error,
            requestedIdCount = result.Recommendations.Count,
            resolvedVisibleCount = outcome.Dtos.Count,
            items = outcome.Details
        });
    }

    /// <summary>Runs the "recently played" section for a user.</summary>
    /// <param name="userId">Jellyfin user id.</param>
    [HttpGet("RecentlyPlayed/Debug")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult RecentlyPlayedDebug([FromQuery] Guid userId)
    {
        if (userId == Guid.Empty)
        {
            return BadRequest(new { error = "userId is required" });
        }

        var result = _recentlyPlayedSection.GetResults(new SectionPayload { UserId = userId, AdditionalData = "recently-played" });
        return Ok(new
        {
            userId,
            count = result.TotalRecordCount,
            items = result.Items.Select(i => new { id = i.Id, name = i.Name, type = i.Type, lastPlayed = i.UserData?.LastPlayedDate })
        });
    }

    /// <summary>Runs one library's recently added section for a user.</summary>
    /// <param name="userId">Jellyfin user id.</param>
    /// <param name="libraryId">Library id.</param>
    [HttpGet("RecentlyAdded/Debug")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult RecentlyAddedDebug([FromQuery] Guid userId, [FromQuery] string libraryId)
    {
        if (userId == Guid.Empty || string.IsNullOrWhiteSpace(libraryId))
        {
            return BadRequest(new { error = "userId and libraryId are required" });
        }

        var result = _recentlyAddedSection.GetResults(new SectionPayload { UserId = userId, AdditionalData = libraryId });
        return Ok(new
        {
            userId,
            libraryId,
            count = result.TotalRecordCount,
            items = result.Items.Select(i => new { id = i.Id, name = i.Name, type = i.Type, dateCreated = i.DateCreated })
        });
    }
}
