namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;

/// <summary>
/// Built-in seasons. The search terms match the seasonal collections on acdb.tv (e.g. "Christmas",
/// "Season: EASTER", "Seasonal - Halloween"), the film-series collections Jellyfin creates itself
/// (e.g. "Star Wars Collection", "Harry Potter Filmreihe") and German names.
/// </summary>
public static class SeasonPresets
{
    /// <summary>Category of holiday presets.</summary>
    public const string Holidays = "Feiertage";

    /// <summary>Category of fan-day presets (film series, comics).</summary>
    public const string FanDays = "Fan-Tage";

    /// <summary>Category of the seasons of the year.</summary>
    public const string YearSeasons = "Jahreszeiten";

    /// <summary>Creates a fresh copy of all presets (used as the default configuration).</summary>
    public static SeasonConfig[] CreateDefaults() => All().ToArray();

    /// <summary>Returns a fresh copy of all presets.</summary>
    public static IEnumerable<SeasonConfig> All()
    {
        // ---- holidays: on by default
        yield return Moving(Holidays, "karneval", "🎭 Karneval & Fasching", "karneval|fasching|fastnacht|carnival|mardi gras",
            DateAnchorKind.Easter, -52, DateAnchorKind.Easter, -46); // Weiberfastnacht .. Aschermittwoch

        yield return Fixed(Holidays, "valentinstag", "❤️ Valentinstag", "valentin", 2, 7, 2, 14);

        yield return Moving(Holidays, "ostern", "🐣 Ostern", "easter|ostern",
            DateAnchorKind.Easter, -14, DateAnchorKind.Easter, 1); // two weeks before .. Ostermontag

        yield return Moving(Holidays, "muttertag", "💐 Muttertag", "mother|muttertag",
            DateAnchorKind.MothersDay, -6, DateAnchorKind.MothersDay, 0); // the week up to Mother's Day

        yield return Fixed(Holidays, "halloween", "🎃 Halloween", "halloween", 10, 1, 10, 31);

        SeasonConfig christmas = Fixed(Holidays, "weihnachten", "🎄 Weihnachten", "christmas|weihnacht|xmas", 12, 1, 12, 26);
        christmas.StartKind = DateAnchorKind.Advent1; // from the 1st Sunday of Advent
        christmas.StartOffset = 0;
        yield return christmas;

        yield return Fixed(Holidays, "silvester", "🎆 Silvester & Neujahr", "new year|silvester|neujahr", 12, 27, 1, 1);

        // ---- fan days: off by default. A single day is short, so each covers a few days around it.
        // Free Comic Book Day: 1st Saturday in May -> Friday .. Sunday.
        yield return Off(NthWeekday(FanDays, "comic-tag", "💥 Free Comic Book Day", "marvel cinematic universe|mcu|avengers|dc extended universe|dc universe|superhero|superheld|comic",
            5, DayOfWeek.Saturday, 1, -1, 1));

        yield return Off(Fixed(FanDays, "star-wars-day", "⚔️ Star Wars Day", "star wars|krieg der sterne", 5, 3, 5, 5)); // May the 4th (+ "Revenge of the 5th")
        yield return Off(Fixed(FanDays, "ghostbusters-day", "👻 Ghostbusters Day", "ghostbusters", 6, 6, 6, 8));
        yield return Off(Fixed(FanDays, "superman-day", "🦸 Superman Day", "superman|man of steel", 6, 10, 6, 12));
        yield return Off(Fixed(FanDays, "harry-potter", "⚡ Harry Potters Geburtstag", "harry potter|wizarding world|phantastische tierwesen|fantastic beasts", 7, 29, 7, 31));
        yield return Off(Fixed(FanDays, "star-trek-day", "🖖 Star Trek Day", "star trek|raumschiff enterprise", 9, 6, 9, 8));

        // Batman Day: DC moves it every year; recent years it was the 3rd Saturday in September.
        yield return Off(NthWeekday(FanDays, "batman-day", "🦇 Batman Day", "batman|dark knight",
            9, DayOfWeek.Saturday, 3, -1, 1));

        yield return Off(Fixed(FanDays, "hobbit-day", "💍 Hobbit Day", "lord of the rings|herr der ringe|hobbit|middle-earth|mittelerde", 9, 20, 9, 22));
        yield return Off(Fixed(FanDays, "james-bond-day", "🍸 James Bond Day", "james bond|007", 10, 3, 10, 5));
        yield return Off(Fixed(FanDays, "zurueck-in-die-zukunft", "🚗 Back to the Future Day", "back to the future|zurück in die zukunft", 10, 19, 10, 21));
        yield return Off(Fixed(FanDays, "alien-day", "👽 Alien Day", "alien", 4, 24, 4, 26)); // LV-426
        yield return Off(Fixed(FanDays, "doctor-who-day", "🟦 Doctor Who Day", "doctor who", 11, 21, 11, 23));
        yield return Off(Fixed(FanDays, "marvel-stan-lee", "🛡️ Marvel: Stan Lees Geburtstag", "marvel cinematic universe|mcu|marvel|avengers", 12, 26, 12, 28));

        // ---- seasons of the year: off by default, they would always show something
        yield return Off(Fixed(YearSeasons, "fruehling", "🌷 Frühling", "spring|frühling|fruehling", 3, 20, 6, 20));
        yield return Off(Fixed(YearSeasons, "sommer", "☀️ Sommer", "summer|sommer", 6, 21, 9, 22));
        yield return Off(Fixed(YearSeasons, "herbst", "🍂 Herbst", "fall|autumn|herbst", 9, 23, 12, 20));
        yield return Off(Fixed(YearSeasons, "winter", "❄️ Winter", "winter", 12, 21, 3, 19));
    }

    private static SeasonConfig Fixed(string category, string id, string title, string terms, int startMonth, int startDay, int endMonth, int endDay) =>
        new()
        {
            Category = category,
            Id = id,
            Title = title,
            MatchTerms = terms,
            StartKind = DateAnchorKind.Fixed,
            StartMonth = startMonth,
            StartDay = startDay,
            EndKind = DateAnchorKind.Fixed,
            EndMonth = endMonth,
            EndDay = endDay
        };

    private static SeasonConfig Moving(string category, string id, string title, string terms, string startKind, int startOffset, string endKind, int endOffset) =>
        new()
        {
            Category = category,
            Id = id,
            Title = title,
            MatchTerms = terms,
            StartKind = startKind,
            StartOffset = startOffset,
            EndKind = endKind,
            EndOffset = endOffset
        };

    /// <summary>A window around the <paramref name="nth"/> <paramref name="weekday"/> of a month.</summary>
    private static SeasonConfig NthWeekday(string category, string id, string title, string terms, int month, DayOfWeek weekday, int nth, int startOffset, int endOffset) =>
        new()
        {
            Category = category,
            Id = id,
            Title = title,
            MatchTerms = terms,
            StartKind = DateAnchorKind.NthWeekday,
            StartMonth = month,
            StartWeekday = (int)weekday,
            StartNth = nth,
            StartOffset = startOffset,
            EndKind = DateAnchorKind.NthWeekday,
            EndMonth = month,
            EndWeekday = (int)weekday,
            EndNth = nth,
            EndOffset = endOffset
        };

    private static SeasonConfig Off(SeasonConfig season)
    {
        season.Enabled = false;
        return season;
    }
}
