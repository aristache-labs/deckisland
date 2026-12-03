// Ported from BrimDeck (MoFeng2223/BrimDeck), renamed for DeckIsland.
using System.Globalization;

namespace DeckIsland.Calendar;

public static class ChineseCalendar
{
    private static readonly ChineseLunisolarCalendar Lunar = new();

    private static readonly string[] MonthNames =
        ["正月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "冬月", "腊月"];

    private static readonly string[] Digits = ["", "一", "二", "三", "四", "五", "六", "七", "八", "九"];

    public static string Describe(DateOnly date)
    {
        var (month, day, leap, known) = LunarOf(date);
        string? term = SolarTerms.Name(date);
        string lunar = "";
        if (known)
        {
            if (term is not null) lunar = term;
            else if (day == 1) lunar = (leap ? "闰" : "") + MonthNames[month - 1];
            else lunar = DayName(day);
        }
        return lunar;
    }

    private static (int Month, int Day, bool Leap, bool Known) LunarOf(DateOnly date)
    {
        try
        {
            var value = date.ToDateTime(TimeOnly.MinValue);
            int year = Lunar.GetYear(value);
            int month = Lunar.GetMonth(value);
            int day = Lunar.GetDayOfMonth(value);
            int leapMonth = Lunar.GetLeapMonth(year);
            bool leap = leapMonth > 0 && month == leapMonth;
            int actual = leapMonth > 0 && month >= leapMonth ? month - 1 : month;
            return (Math.Clamp(actual, 1, 12), Math.Clamp(day, 1, 30), leap, true);
        }
        catch (ArgumentOutOfRangeException) { return (0, 0, false, false); }
    }

    private static string DayName(int day) => day switch
    {
        <= 0 or > 30 => "",
        10 => "初十",
        20 => "二十",
        30 => "三十",
        _ => (day / 10) switch { 0 => "初", 1 => "十", 2 => "廿", _ => "三" } + Digits[day % 10]
    };
}
