using Jellyfin.Plugin.HomeSectionsPlus.Configuration;
using Jellyfin.Plugin.HomeSectionsPlus.HomeScreen;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Streamystats;

/// <summary>
/// Results provider for the Streamystats movie / series sections (told apart by
/// <c>AdditionalData</c>: <c>"Movie"</c> or <c>"Series"</c>). Never throws: any failure yields an
/// empty section, which HSS' web client hides.
/// </summary>
public sealed class StreamystatsSection
{
    /// <summary><c>AdditionalData</c> of the movie section.</summary>
    public const string MovieAdditionalData = "Movie";

    /// <summary><c>AdditionalData</c> of the series section.</summary>
    public const string SeriesAdditionalData = "Series";

    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IDtoService _dtoService;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IServerApplicationHost _appHost;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<StreamystatsSection> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamystatsSection"/> class.
    /// Only core Jellyfin services are injected so instantiation from the HSS service provider cannot fail.
    /// </summary>
    public StreamystatsSection(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IDtoService dtoService,
        IHttpClientFactory httpClientFactory,
        IServerApplicationHost appHost,
        ILoggerFactory loggerFactory)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _dtoService = dtoService;
        _httpClientFactory = httpClientFactory;
        _appHost = appHost;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<StreamystatsSection>();
    }

    /// <summary>Entry point invoked by HSS. Never throws.</summary>
    public QueryResult<BaseItemDto> GetResults(SectionPayload payload)
    {
        try
        {
            PluginConfiguration config = Plugin.Config;
            string type = NormalizeType(payload.AdditionalData);

            bool sectionEnabled = type == SeriesAdditionalData
                ? config.StreamystatsSeriesSectionEnabled
                : config.StreamystatsMovieSectionEnabled;

            if (!config.StreamystatsEnabled || !sectionEnabled || payload.UserId == Guid.Empty)
            {
                return Empty();
            }

            var client = new StreamystatsClient(_httpClientFactory, _loggerFactory.CreateLogger<StreamystatsClient>());

            StreamystatsResult result = client
                .GetRecommendationsAsync(payload.UserId, type, _appHost.SystemId, CancellationToken.None)
                .ConfigureAwait(false)
                .GetAwaiter()
                .GetResult();

            if (!result.Success)
            {
                _logger.LogWarning(
                    "HomeSectionsPlus/Streamystats ({Type}): upstream call unsuccessful ({Error}); returning empty section.",
                    type,
                    result.Error ?? "unknown");
                return Empty();
            }

            if (result.Recommendations.Count == 0)
            {
                return Empty();
            }

            var resolver = new RecommendationResolver(_libraryManager, _userManager, _dtoService, _logger);
            ResolveOutcome outcome = resolver.Resolve(
                payload.UserId,
                result.Recommendations,
                config.StreamystatsShowMatchPercentage,
                config.StreamystatsHideWatched);

            _logger.LogInformation(
                "HomeSectionsPlus/Streamystats ({Type}): {Requested} id(s) from Streamystats, {Resolved} visible for user {User}.",
                type,
                result.Recommendations.Count,
                outcome.Dtos.Count,
                payload.UserId);

            return outcome.Dtos.Count == 0
                ? Empty()
                : new QueryResult<BaseItemDto>(0, outcome.Dtos.Count, outcome.Dtos.ToArray());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HomeSectionsPlus/Streamystats: unexpected failure; returning empty section.");
            return Empty();
        }
    }

    /// <summary>Maps <c>AdditionalData</c> to the Streamystats <c>type</c> value.</summary>
    public static string NormalizeType(string? additionalData) =>
        additionalData?.Trim().ToLowerInvariant() switch
        {
            "series" or "show" or "tv" => SeriesAdditionalData,
            "all" => "all",
            _ => MovieAdditionalData
        };

    private static QueryResult<BaseItemDto> Empty() => new(0, 0, Array.Empty<BaseItemDto>());
}
