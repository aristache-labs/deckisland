namespace DeckIsland.Core;

// Ported from BrimDeck (RainLevels.cs), without its China grades: the grades of rain for the bars of the next two hours, each from
// the millimetres that fall in one bar's span (15 minutes from Open-Meteo), by the American Meteorological Society's rates: light up
// to 2.5 mm an hour, moderate 2.6 to 7.6, heavy over 7.6, scaled to the span as if the rain kept its rate. Snow has no such grades.
public static class RainLevels
{
    public sealed record Level(string Name, double From, bool Above);

    private static readonly (string Zh, string En, double PerHour)[] Grades =
        [("小雨", "Light", 0), ("中雨", "Moderate", 2.5), ("大雨", "Heavy", 7.6)];

    // The grades in order, each from the amount in one span; a grade starts above its figure.
    public static Level[] For(int spanMinutes) =>
        [.. Grades.Select(level => new Level(Loc.T(level.Zh, level.En), level.PerHour * spanMinutes / 60, true))];

    // The grade an amount above 0 is in.
    public static int Of(Level[] levels, double amount)
    {
        int found = 0;
        for (int i = 1; i < levels.Length; i++)
            if (levels[i].Above ? amount > levels[i].From + 1e-9 : amount >= levels[i].From - 1e-9) found = i;
        return found;
    }
}
