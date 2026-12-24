using DeckIsland.Core;

internal static class TextScaleTests
{
    public static void Run(Action<string, bool> check)
    {
        check("Text size: at 100 % nothing changes", TextScales.Combined(1, 1) == 1 && TextScales.Combined(1.5, 1) == 1.5 && TextScales.Within(1, 840, 400) == 1);
        check("Text size: it multiplies the panel's scale, up to twice", TextScales.Combined(1, 1.5) == 1.5 && TextScales.Combined(1.5, 1.2) is > 1.79 and < 1.81 && TextScales.Combined(1.5, 2.25) == 2 && TextScales.Combined(1, 2.25) == 2);
        check("Text size: a larger scale of its own is kept", TextScales.Combined(3, 1.5) == 3);
        check("Text size: a factor that cannot be counts as 100 %", TextScales.Fit(double.NaN) == 1 && TextScales.Fit(0) == 1 && TextScales.Fit(double.PositiveInfinity) == 1 && TextScales.Fit(9) == 2.25);
        check("Text size: only as far as the screen has room", TextScales.Within(2.25, 840, 1200) is > 1.42 and < 1.43 && TextScales.Within(2.25, 840, 5000) == 2 && TextScales.Within(2, 840, 600) == 1 && TextScales.Within(2, 0, 600) == 1);
    }
}
