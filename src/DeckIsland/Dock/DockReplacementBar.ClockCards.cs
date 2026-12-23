using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DeckIsland.Core;
using T = DeckIsland.Core.DockReplacementTime;

namespace DeckIsland;

// The Clock widget's card styles: Card Clock, Card Today and Card Flip.
internal sealed partial class DockReplacementBar
{
    private const double FlapWidth = 20, FlapHeight = 30;
    private static readonly TimeSpan FlapHalf = TimeSpan.FromMilliseconds(300);
    private static readonly Brush DeepRed = Frozen(Color.FromRgb(0xC4, 0x1E, 0x16));

    // One line of figures in several sizes on one baseline, no taller than `height`.
    private static TextBlock CardLine(double height, params (string Text, double Size, Brush Ink, FontWeight Weight)[] parts)
    {
        var line = CardText("", parts[0].Size, parts[0].Ink, parts[0].Weight);
        line.LineHeight = height; line.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        foreach (var (text, size, ink, weight) in parts)
            line.Inlines.Add(new Run(text) { FontSize = size, Foreground = ink, FontWeight = weight });
        return line;
    }

    // The time, with its seconds when asked, and the day period, over the date.
    private FrameworkElement CardClockFace()
    {
        var now = DateTime.Now;
        var grey = CardTone(CardGrey);
        List<(string, double, Brush, FontWeight)> time =
            [(T.ClockText(now.Hour, now.Minute, H12), 21, _ink, FontWeights.Bold)];
        if (_settings.ClockSeconds) time.Add(($":{now:ss}", 14, grey, FontWeights.Bold));
        if (H12) time.Add((" " + Period(now), 9, _ink, FontWeights.Bold));
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 9, 0) };
        column.Children.Add(CardLine(21, [.. time]));
        column.Children.Add(CardLine(12, (now.ToString(Loc.T("M月d日 ddd", "ddd d MMM"), CultureInfo.CurrentCulture), 9.5, grey, FontWeights.Medium)));
        return Card(double.NaN, column);
    }

    // The weekday and date, a rule, then the time over the weather now.
    private FrameworkElement CardTodayFace()
    {
        var now = DateTime.Now;
        var culture = CultureInfo.CurrentCulture;
        // The calendar's red is too pale for small text on a light bar.
        var red = _tint.R + _tint.G + _tint.B > 382 ? DeepRed : CalendarRed;
        var day = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        day.Children.Add(CardLine(12, (now.ToString("dddd", culture).ToUpper(culture), 9, CardTone(red), FontWeights.Bold)));
        day.Children.Add(CardLine(18, (now.ToString(Loc.T("M月d日", "MMM d"), culture), 15, _ink, FontWeights.Bold)));

        List<(string, double, Brush, FontWeight)> figures = [(T.ClockText(now.Hour, now.Minute, H12), 14.5, _ink, FontWeights.Bold)];
        if (_settings.ClockSeconds) figures.Add(($":{now:ss}", 11, CardTone(CardGrey), FontWeights.Bold));
        if (H12) figures.Add((" " + Period(now), 9, _ink, FontWeights.Bold));
        var time = CardLine(17, [.. figures]);
        time.HorizontalAlignment = HorizontalAlignment.Right;
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { time } };
        if (WeatherReadingNow is { } r)
        {
            var (icon, set) = DockShared.StaticWeatherPicture(14);
            set(r.Code, r.Daylight);
            var degrees = CardLine(14, (Deg(r.Temperature), 10.5, CardTone(CardGrey), FontWeights.SemiBold));
            degrees.Margin = new Thickness(4, 0, 0, 0); degrees.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { icon, degrees } });
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 9, 0) };
        row.Children.Add(day);
        row.Children.Add(new Border { Width = 1, Height = 22, Background = CardTone(CardDash), Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(right);
        return Card(double.NaN, row);
    }

    private string? _flapsWas;

    // Two flaps each for the hour, the minute and, when asked, the second; the ones that changed turn over.
    private FrameworkElement CardFlipFace()
    {
        var now = DateTime.Now;
        string text = T.ClockText(now.Hour, now.Minute, H12).Replace(":", "").PadLeft(4, '0') + (_settings.ClockSeconds ? now.ToString("ss") : ""), was = _flapsWas ?? text;
        _flapsWas = text;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, H12 ? 7 : 4, 0) };
        for (int i = 0; i < text.Length; i++)
        {
            var flap = Flap(was[i], text[i]);
            flap.Margin = new Thickness(i == 0 ? 0 : i % 2 == 0 ? 6 : 2, 0, 0, 0);
            row.Children.Add(flap);
        }
        if (H12)
        {
            var period = CardLine(12, (Period(now), 9.5, CardTone(CardGrey), FontWeights.Bold));
            period.Margin = new Thickness(5, 0, 0, 4); period.VerticalAlignment = VerticalAlignment.Bottom;
            row.Children.Add(period);
        }
        return Card(double.NaN, row);
    }

    // A split flap: the old figure's top half falls to the hinge, then the new one's bottom half lands, each darker as it turns away.
    private Grid Flap(char from, char to)
    {
        var flap = new Grid { Width = FlapWidth, Height = FlapHeight, VerticalAlignment = VerticalAlignment.Center };
        if (from == to || ReducedMotion)
        {
            flap.Children.Add(FlapSide(to));
        }
        else
        {
            flap.Children.Add(FlapPart(to, top: true));
            flap.Children.Add(FlapPart(from, top: false));
            flap.Children.Add(Falling(FlapPart(from, top: true), 0, 90, TimeSpan.Zero));
            flap.Children.Add(Falling(FlapPart(to, top: false), 90, 0, FlapHalf));
        }
        flap.Children.Add(new Border { Height = 1, Background = _highContrast ? _ink : Frozen(_tint), Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
        return flap;
    }

    private Border FlapSide(char figure)
    {
        var text = CardText(figure.ToString(), 22, _ink, FontWeights.Bold);
        text.HorizontalAlignment = HorizontalAlignment.Center; text.VerticalAlignment = VerticalAlignment.Center;
        return new Border { CornerRadius = new CornerRadius(5), Background = _highContrast ? SystemColors.WindowBrush : Frozen(Lifted(0.22)), Child = text };
    }

    private Grid FlapPart(char figure, bool top) => new()
    {
        Clip = new RectangleGeometry(new Rect(0, top ? 0 : FlapHeight / 2, FlapWidth, FlapHeight / 2)), Children = { FlapSide(figure) },
    };

    // Turns a half about the hinge. WPF's 2D has no rotateX, so its height follows the angle's cosine, as the eye would see it.
    private static Grid Falling(Grid part, double from, double to, TimeSpan after)
    {
        const int steps = 12;
        bool falls = to > from;
        var turn = new ScaleTransform(1, Math.Cos(from * Math.PI / 180), 0, FlapHeight / 2);
        var shade = new Border { CornerRadius = new CornerRadius(5), Background = Brushes.Black, Opacity = 0 };
        part.Children.Add(shade);
        part.RenderTransform = turn;
        var height = new DoubleAnimationUsingKeyFrames { BeginTime = after, Duration = FlapHalf };
        var dark = new DoubleAnimationUsingKeyFrames { BeginTime = after, Duration = FlapHalf };
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps, eased = falls ? t * t : 1 - (1 - t) * (1 - t), angle = from + (to - from) * eased;
            var at = KeyTime.FromPercent(t);
            height.KeyFrames.Add(new LinearDoubleKeyFrame(Math.Max(0, Math.Cos(angle * Math.PI / 180)), at));
            dark.KeyFrames.Add(new LinearDoubleKeyFrame(0.45 * angle / 90, at));
        }
        turn.BeginAnimation(ScaleTransform.ScaleYProperty, height);
        shade.BeginAnimation(OpacityProperty, dark);
        return part;
    }
}
