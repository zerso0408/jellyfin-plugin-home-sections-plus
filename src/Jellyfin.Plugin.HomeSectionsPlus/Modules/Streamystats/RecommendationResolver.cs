using System.Globalization;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Streamystats;

/// <summary>
/// Per-resolved-item diagnostic record used by the debug endpoint.
/// </summary>
public sealed record ResolvedItemInfo(
    string RequestedId,
    bool Found,
    bool Visible,
    string? Name,
    string? Type,
    double? Similarity);

/// <summary>
/// Outcome of resolving a list of Streamystats recommendations into Jellyfin DTOs.
/// </summary>
public sealed record ResolveOutcome(
    IReadOnlyList<BaseItemDto> Dtos,
    IReadOnlyList<ResolvedItemInfo> Details);

/// <summary>
/// Resolves Streamystats recommendations into <see cref="BaseItemDto"/>s with user context,
/// filtering out items that are missing or not visible to the user, and preserving the input order.
/// Clicking a resulting card in Jellyfin opens the item's detail page natively (the DTO carries the
/// real item id and server id).
/// </summary>
public sealed class RecommendationResolver
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IDtoService _dtoService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecommendationResolver"/> class.
    /// </summary>
    public RecommendationResolver(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IDtoService dtoService,
        ILogger logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _dtoService = dtoService;
        _logger = logger;
    }

    /// <summary>
    /// Resolves <paramref name="recommendations"/> for <paramref name="userId"/>.
    /// </summary>
    /// <param name="userId">The user whose visibility rules and user-data context apply.</param>
    /// <param name="recommendations">Recommendations in Streamystats order.</param>
    /// <param name="appendMatchPercentage">
    /// When true, and a recommendation carries a similarity score, append e.g. <c> · 97%</c> to the
    /// DTO's display name (Jellyfin has no native match badge on section cards).
    /// </param>
    /// <param name="hideWatched">When true, items the user has already fully watched are dropped.</param>
    public ResolveOutcome Resolve(
        Guid userId,
        IReadOnlyList<StreamystatsRecommendation> recommendations,
        bool appendMatchPercentage = false,
        bool hideWatched = false)
    {
        var details = new List<ResolvedItemInfo>(recommendations.Count);
        var ordered = new List<(BaseItem Item, double? Similarity)>(recommendations.Count);

        User? user = userId == Guid.Empty ? null : _userManager.GetUserById(userId);

        foreach (StreamystatsRecommendation rec in recommendations)
        {
            if (!Guid.TryParse(rec.Id, out Guid guid))
            {
                details.Add(new ResolvedItemInfo(rec.Id, false, false, null, "InvalidGuid", rec.Similarity));
                continue;
            }

            BaseItem? item = _libraryManager.GetItemById(guid);
            if (item is null)
            {
                details.Add(new ResolvedItemInfo(rec.Id, false, false, null, null, rec.Similarity));
                continue;
            }

            bool visible = user is null || item.IsVisibleStandalone(user);
            details.Add(new ResolvedItemInfo(rec.Id, true, visible, item.Name, item.GetBaseItemKind().ToString(), rec.Similarity));

            if (visible)
            {
                ordered.Add((item, rec.Similarity));
            }
        }

        if (ordered.Count == 0)
        {
            return new ResolveOutcome(Array.Empty<BaseItemDto>(), details);
        }

        var dtoOptions = new DtoOptions
        {
            Fields = new[]
            {
                ItemFields.PrimaryImageAspectRatio,
                ItemFields.MediaSourceCount
            }
        };

        IReadOnlyList<BaseItemDto> dtos = _dtoService.GetBaseItemDtos(
            ordered.Select(o => o.Item).ToList(),
            dtoOptions,
            user);

        // GetBaseItemDtos does not guarantee input order; restore the Streamystats order.
        var byId = dtos.GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First());
        var orderedDtos = new List<BaseItemDto>(ordered.Count);
        foreach ((BaseItem item, double? similarity) in ordered)
        {
            if (!byId.TryGetValue(item.Id, out BaseItemDto? dto))
            {
                continue;
            }

            if (hideWatched && dto.UserData?.Played == true)
            {
                continue;
            }

            if (appendMatchPercentage && similarity is > 0 and <= 1 && !string.IsNullOrEmpty(dto.Name))
            {
                int pct = (int)Math.Round(similarity.Value * 100, MidpointRounding.AwayFromZero);
                dto.Name = string.Format(CultureInfo.InvariantCulture, "{0} · {1}%", dto.Name, pct);
            }

            orderedDtos.Add(dto);
        }

        return new ResolveOutcome(orderedDtos, details);
    }
}
