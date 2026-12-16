namespace Jellyfin.Plugin.HomeSectionsPlus.Modules.Seasonal;

/// <summary>A concrete date window of a season in one particular year.</summary>
/// <param name="Start">First day (inclusive).</param>
/// <param name="End">Last day (inclusive).</param>
public sealed record SeasonWindow(DateOnly Start, DateOnly End)
{
    /// <summary>Returns whether <paramref name="date"/> lies inside the window.</summary>
    public bool Contains(DateOnly date) => date >= Start && date <= End;
}

/// <summary>
/// Turns a <see cref="SeasonConfig"/> into concrete date windows. Windows may cross the turn of
/// the year (e.g. 21.12. – 19.03.): when the end falls before the start in the same year, the end
/// is taken from the following year.
/// </summary>
public static class SeasonCalendar
{
    /// <summary>
    /// Returns the window containing <paramref name="date"/>, or null when the season is not
    /// running on that day.
    /// </summary>
    public static SeasonWindow? ActiveWindow(SeasonConfig season, DateOnly date)
    {
        // A window that crosses the year boundary may have started last year.
        foreach (int year in new[] { date.Year - 1, date.Year })
        {
            SeasonWindow? window = WindowStartingIn(season, year);
            if (window is not null && window.Contains(date))
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the window that is running on <paramref name="date"/> or, if none, the next one
    /// to come.
    /// </summary>
    public static SeasonWindow? CurrentOrNextWindow(SeasonConfig season, DateOnly date)
    {
        foreach (int year in new[] { date.Year - 1, date.Year, date.Year + 1 })
        {
            SeasonWindow? window = WindowStartingIn(season, year);
            if (window is not null && window.End >= date)
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>Returns the window whose first day falls in <paramref name="year"/>, or null if the config is invalid.</summary>
    public static SeasonWindow? WindowStartingIn(SeasonConfig season, int year)
    {
        DateOnly? start = ResolveStart(season, year);
        DateOnly? end = ResolveEnd(season, year);

        if (start is null || end is null)
        {
            return null;
        }

        if (end < start)
        {
            end = ResolveEnd(season, year + 1);
            if (end is null || end < start)
            {
                return null;
            }
        }

        return new SeasonWindow(start.Value, end.Value);
    }

    private static DateOnly? ResolveStart(SeasonConfig s, int year) =>
        Resolve(s.StartKind, s.StartMonth, s.StartDay, s.StartOffset, year, s.StartWeekday, s.StartNth);

    private static DateOnly? ResolveEnd(SeasonConfig s, int year) =>
        Resolve(s.EndKind, s.EndMonth, s.EndDay, s.EndOffset, year, s.EndWeekday, s.EndNth);

    /// <summary>Resolves one anchor to a date in <paramref name="year"/>.</summary>
    public static DateOnly? Resolve(string? kind, int month, int day, int offset, int year, int weekday = 6, int nth = 1)
    {
        if (year < 2 || year > 9997)
        {
            return null;
        }

        switch (kind)
        {
            case DateAnchorKind.NthWeekday:
                DateOnly? nthDay = NthWeekdayOfMonth(year, month, weekday, nth);
                return nthDay?.AddDays(offset);

            case DateAnchorKind.Easter:
                return EasterSunday(year).AddDays(offset);

            case DateAnchorKind.Advent1:
                return FirstAdvent(year).AddDays(offset);

            case DateAnchorKind.MothersDay:
                return GermanMothersDay(year).AddDays(offset);

            default:
                if (month is < 1 or > 12 || day < 1)
                {
                    return null;
                }

                // 29.02. in a non-leap year becomes 28.02.
                int clampedDay = Math.Min(day, DateTime.DaysInMonth(year, month));
                return new DateOnly(year, month, clampedDay);
        }
    }

    /// <summary>Easter Sunday (Gregorian calendar, anonymous algorithm).</summary>
    public static DateOnly EasterSunday(int year)
    {
        int a = year % 19;
        int b = year / 100;
        int c = year % 100;
        int d = b / 4;
        int e = b % 4;
        int f = (b + 8) / 25;
        int g = (b - f + 1) / 3;
        int h = ((19 * a) + b - d - g + 15) % 30;
        int i = c / 4;
        int k = c % 4;
        int l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        int m = (a + (11 * h) + (22 * l)) / 451;
        int month = (h + l - (7 * m) + 114) / 31;
        int day = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(year, month, day);
    }

    /// <summary>First Sunday of Advent: four Sundays before Christmas (27.11. – 03.12.).</summary>
    public static DateOnly FirstAdvent(int year)
    {
        // The 4th Advent is the last Sunday on or before 24.12.
        var christmasEve = new DateOnly(year, 12, 24);
        DateOnly fourthAdvent = christmasEve.AddDays(-(int)christmasEve.DayOfWeek);
        return fourthAdvent.AddDays(-21);
    }

    /// <summary>Mother's Day in Germany: second Sunday in May.</summary>
    public static DateOnly GermanMothersDay(int year) => NthWeekdayOfMonth(year, 5, (int)DayOfWeek.Sunday, 2)!.Value;

    /// <summary>
    /// The <paramref name="nth"/> given <paramref name="weekday"/> (0 = Sunday … 6 = Saturday) of a month;
    /// <paramref name="nth"/> = -1 means the last one. Null if the month has no such day (e.g. a 5th Monday).
    /// </summary>
    public static DateOnly? NthWeekdayOfMonth(int year, int month, int weekday, int nth)
    {
        if (month is < 1 or > 12 || weekday is < 0 or > 6 || nth is 0 or < -1 or > 5)
        {
            return null;
        }

        if (nth == -1)
        {
            var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
            int back = ((int)last.DayOfWeek - weekday + 7) % 7;
            return last.AddDays(-back);
        }

        var first = new DateOnly(year, month, 1);
        int forward = (weekday - (int)first.DayOfWeek + 7) % 7;
        DateOnly result = first.AddDays(forward + (7 * (nth - 1)));
        return result.Month == month ? result : null;
    }
}
