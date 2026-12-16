namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Streamystats;

/// <summary>
/// A single recommended item from Streamystats: a Jellyfin item id plus an optional match score.
/// </summary>
/// <param name="Id">The Jellyfin item id.</param>
/// <param name="Similarity">
/// Match score in the range 0-1 when available (only for <c>format=full</c>); null for <c>format=ids</c>.
/// </param>
public sealed record StreamystatsRecommendation(string Id, double? Similarity);
