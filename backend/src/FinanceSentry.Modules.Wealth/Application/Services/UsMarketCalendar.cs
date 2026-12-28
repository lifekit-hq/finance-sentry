namespace FinanceSentry.Modules.Wealth.Application.Services;

/// <summary>
/// The days the US stock exchanges trade: weekdays other than the NYSE holidays. A holiday capture of a brokerage feed
/// repeats the last session's close, so <see cref="FrozenQuoteDetector"/> must not count it as a session.
/// </summary>
public static class UsMarketCalendar
{
    public static bool IsTradingDay(DateOnly date)
        => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !IsHoliday(date);

    public static bool IsHoliday(DateOnly date)
    {
        var year = date.Year;
        // A holiday on a Saturday closes the Friday before and on a Sunday the Monday after, except New Year's Day: a
        // Saturday 1 January closes nothing.
        return date == Observed(new DateOnly(year, 1, 1), shiftSaturday: false)
            || date == NthWeekday(year, 1, DayOfWeek.Monday, 3)
            || date == NthWeekday(year, 2, DayOfWeek.Monday, 3)
            || date == Easter(year).AddDays(-2)
            || date == LastWeekday(year, 5, DayOfWeek.Monday)
            || date == Observed(new DateOnly(year, 6, 19), shiftSaturday: true)
            || date == Observed(new DateOnly(year, 7, 4), shiftSaturday: true)
            || date == NthWeekday(year, 9, DayOfWeek.Monday, 1)
            || date == NthWeekday(year, 11, DayOfWeek.Thursday, 4)
            || date == Observed(new DateOnly(year, 12, 25), shiftSaturday: true);
    }

    private static DateOnly Observed(DateOnly holiday, bool shiftSaturday) => holiday.DayOfWeek switch
    {
        DayOfWeek.Saturday when shiftSaturday => holiday.AddDays(-1),
        DayOfWeek.Sunday => holiday.AddDays(1),
        _ => holiday,
    };

    private static DateOnly NthWeekday(int year, int month, DayOfWeek day, int n)
    {
        var first = new DateOnly(year, month, 1);
        return first.AddDays(((int)day - (int)first.DayOfWeek + 7) % 7 + 7 * (n - 1));
    }

    private static DateOnly LastWeekday(int year, int month, DayOfWeek day)
    {
        var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        return last.AddDays(-(((int)last.DayOfWeek - (int)day + 7) % 7));
    }

    // Anonymous Gregorian algorithm (Meeus/Jones/Butcher).
    private static DateOnly Easter(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var dayOfMonth = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, dayOfMonth);
    }
}
