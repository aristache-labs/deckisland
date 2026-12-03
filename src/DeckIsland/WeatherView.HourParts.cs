using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;

// Ported from BrimDeck (BrimDeck-Example), adapted to DeckIsland: Open-Meteo is the only weather source.
namespace DeckIsland;

// The chart's small parts and an hour's tip (split from WeatherView.Hours.cs to keep it under 800 lines).
internal sealed partial class WeatherView
{
    private static void Add(Canvas canvas, UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x); Canvas.SetTop(element, y);
        canvas.Children.Add(element);
    }

    // Whole degrees from the source make steps; a light average of each hour with its neighbours rounds them off.
    private static double?[] Smooth(double?[] values)
    {
        var known = values.Where(value => value is not null).Select(value => value!.Value).ToArray();
        if (known.Length < 3 || known.Any(value => Math.Abs(value - Math.Round(value)) > .001)) return values;
        var smooth = new double?[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is not { } value) continue;
            double before = i > 0 && values[i - 1] is { } b ? b : value, after = i + 1 < values.Length && values[i + 1] is { } a ? a : value;
            smooth[i] = i == 0 ? value : (before + 2 * value + after) / 4;
        }
        return smooth;
    }

    // A smooth line through the points (a monotone cubic: no overshoot between two hours).
    private static PathGeometry SmoothPath(List<Point> points)
    {
        int n = points.Count;
        var slopes = new double[n];
        var d = new double[n - 1];
        for (int i = 0; i < n - 1; i++) d[i] = (points[i + 1].Y - points[i].Y) / (points[i + 1].X - points[i].X);
        slopes[0] = d[0]; slopes[n - 1] = d[n - 2];
        for (int i = 1; i < n - 1; i++) slopes[i] = d[i - 1] * d[i] <= 0 ? 0 : (d[i - 1] + d[i]) / 2;
        for (int i = 0; i < n - 1; i++)
        {
            if (Math.Abs(d[i]) < 1e-9) { slopes[i] = slopes[i + 1] = 0; continue; }
            double a = slopes[i] / d[i], b = slopes[i + 1] / d[i], h = a * a + b * b;
            if (h > 9) { double t = 3 / Math.Sqrt(h); slopes[i] = t * a * d[i]; slopes[i + 1] = t * b * d[i]; }
        }
        var figure = new PathFigure { StartPoint = points[0], IsFilled = true };
        for (int i = 0; i < n - 1; i++)
        {
            double dx = (points[i + 1].X - points[i].X) / 3;
            figure.Segments.Add(new BezierSegment(new Point(points[i].X + dx, points[i].Y + slopes[i] * dx), new Point(points[i + 1].X - dx, points[i + 1].Y - slopes[i + 1] * dx), points[i + 1], true));
        }
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    // The tip of an hour: "16时  小雨 11°C  降水概率 80%  东北风 4 级  空气 优", and the humidity and amount where the source gives them.
    private FrameworkElement HourTip(WeatherSnapshot s, HourPoint hour, DateTime time, double? temperature, double room)
    {
        var line = new TextBlock { FontFamily = UI.PanelFont, FontSize = 11.5, Foreground = UI.Brush(Look.Primary), TextWrapping = TextWrapping.NoWrap };
        Typography.SetNumeralAlignment(line, FontNumeralAlignment.Tabular);
        line.Inlines.Add(new Run(WeatherText.Hour(time.Hour)) { FontWeight = FontWeights.SemiBold });
        var main = new List<string>();
        if (hour.Code is { } code) main.Add(WeatherText.Condition(code, Daytime(s, time)));
        if (temperature is not null) main.Add(Degree(temperature));
        if (main.Count > 0) line.Inlines.Add(new Run("　" + string.Join(" ", main)));
        var rest = new List<string>();
        if (hour.RainProb is { } chance) rest.Add(Loc.T("降水概率 ", "Chance of precipitation ") + WeatherText.Percent(chance));
        if (WeatherText.Wind(hour.WindKmh, null, hour.WindDirDeg, null, Prefs.Wind, wind: true) is { } wind) rest.Add(wind);
        if (hour.Aqi is { } aqi) rest.Add(Loc.T("空气 ", "Air ") + WeatherText.AirLevel(aqi));
        if (hour.Humidity is { } humidity) rest.Add(Loc.T("湿度 ", "Humidity ") + WeatherText.Percent(humidity));
        if (hour.PrecipMm is { } amount && amount > 0) rest.Add(amount.ToString("0.#", CultureInfo.InvariantCulture) + " mm");
        // Readings that would not fit in the chart's width are left out from the end.
        // 24 high, the words centred in it by their ink.
        var tip = new Border { Background = UI.Brush(Look.Hex("tooltip")), BorderBrush = UI.Brush(Look.Hex("tooltipBorder")), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Look.Corner(6)), Padding = new Thickness(8, 0, 8, 0), Height = 24, Child = new WeatherInkText(line) };
        Run? extra = null;
        while (true)
        {
            if (extra is not null) line.Inlines.Remove(extra);
            extra = rest.Count > 0 ? new Run("　" + string.Join("　", rest)) { Foreground = UI.Brush(Look.Secondary) } : null;
            if (extra is not null) line.Inlines.Add(extra);
            tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (tip.DesiredSize.Width <= room || rest.Count == 0) break;
            rest.RemoveAt(rest.Count - 1);
        }
        return tip;
    }
}
