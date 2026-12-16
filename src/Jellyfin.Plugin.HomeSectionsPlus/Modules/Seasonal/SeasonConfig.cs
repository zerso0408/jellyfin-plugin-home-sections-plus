namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;

/// <summary>
/// One season: a collection whose content is shown as its own home screen section during a
/// yearly recurring date window.
/// </summary>
public class SeasonConfig
{
    /// <summary>
    /// Gets or sets the stable id (letters, digits, dashes). It is part of the HSS section id, so
    /// changing it makes HSS treat the season as a new section.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether this season is active.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets the section title shown on the home screen.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the id of the collection (BoxSet) to show. When empty, the collection is
    /// looked up by <see cref="MatchTerms"/> instead.
    /// </summary>
    public string CollectionId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets search terms, separated by <c>|</c>, used to find a collection by name when
    /// <see cref="CollectionId"/> is empty (e.g. <c>christmas|weihnacht</c>).
    /// </summary>
    public string MatchTerms { get; set; } = string.Empty;

    /// <summary>Gets or sets the anchor of the first day. See <see cref="DateAnchorKind"/>.</summary>
    public string StartKind { get; set; } = DateAnchorKind.Fixed;

    /// <summary>Gets or sets the month of the first day (only for <see cref="DateAnchorKind.Fixed"/>).</summary>
    public int StartMonth { get; set; } = 1;

    /// <summary>Gets or sets the day of the first day (only for <see cref="DateAnchorKind.Fixed"/>).</summary>
    public int StartDay { get; set; } = 1;

    /// <summary>Gets or sets the offset in days from a moving anchor (Easter, 1st Advent, Mother's Day, nth weekday).</summary>
    public int StartOffset { get; set; }

    /// <summary>Gets or sets the weekday for <see cref="DateAnchorKind.NthWeekday"/> (0 = Sunday … 6 = Saturday).</summary>
    public int StartWeekday { get; set; } = 6;

    /// <summary>Gets or sets which occurrence for <see cref="DateAnchorKind.NthWeekday"/>: 1–5, or -1 for the last one.</summary>
    public int StartNth { get; set; } = 1;

    /// <summary>Gets or sets the anchor of the last day. See <see cref="DateAnchorKind"/>.</summary>
    public string EndKind { get; set; } = DateAnchorKind.Fixed;

    /// <summary>Gets or sets the month of the last day (only for <see cref="DateAnchorKind.Fixed"/>).</summary>
    public int EndMonth { get; set; } = 1;

    /// <summary>Gets or sets the day of the last day (only for <see cref="DateAnchorKind.Fixed"/>).</summary>
    public int EndDay { get; set; } = 1;

    /// <summary>Gets or sets the offset in days from a moving anchor.</summary>
    public int EndOffset { get; set; }

    /// <summary>Gets or sets the weekday for <see cref="DateAnchorKind.NthWeekday"/> (0 = Sunday … 6 = Saturday).</summary>
    public int EndWeekday { get; set; } = 6;

    /// <summary>Gets or sets which occurrence for <see cref="DateAnchorKind.NthWeekday"/>: 1–5, or -1 for the last one.</summary>
    public int EndNth { get; set; } = 1;

    /// <summary>
    /// Gets or sets the preset group, used only to sort presets in the config page
    /// (<c>Feiertage</c>, <c>Fan-Tage</c>, <c>Jahreszeiten</c>).
    /// </summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Gets or sets how many items the section shows (1-100).</summary>
    public int Limit { get; set; } = 20;

    /// <summary>Gets or sets the sort order. See <see cref="SeasonSortOrder"/>.</summary>
    public string SortOrder { get; set; } = SeasonSortOrder.RandomDaily;

    /// <summary>Gets or sets a value indicating whether fully watched items are dropped.</summary>
    public bool HideWatched { get; set; }
}

/// <summary>What a season's start or end date is anchored to.</summary>
public static class DateAnchorKind
{
    /// <summary>A fixed day every year (month + day).</summary>
    public const string Fixed = "Fixed";

    /// <summary>Easter Sunday plus an offset in days.</summary>
    public const string Easter = "Easter";

    /// <summary>First Sunday of Advent plus an offset in days.</summary>
    public const string Advent1 = "Advent1";

    /// <summary>Mother's Day in Germany (second Sunday in May) plus an offset in days.</summary>
    public const string MothersDay = "MothersDay";

    /// <summary>The n-th (or last) given weekday of a month, e.g. the 1st Saturday in May, plus an offset in days.</summary>
    public const string NthWeekday = "NthWeekday";
}

/// <summary>How a season's items are ordered.</summary>
public static class SeasonSortOrder
{
    /// <summary>Shuffled, but stable for the same user on the same day.</summary>
    public const string RandomDaily = "RandomDaily";

    /// <summary>Newest release first.</summary>
    public const string Newest = "Newest";

    /// <summary>Highest community rating first.</summary>
    public const string Rating = "Rating";

    /// <summary>Alphabetical.</summary>
    public const string Name = "Name";

    /// <summary>The order the collection itself has.</summary>
    public const string Collection = "Collection";
}
