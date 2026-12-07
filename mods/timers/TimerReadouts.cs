using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Loc = DeckIsland.ModuleLocalization;
using UI = DeckIsland.ModuleUi;
using Soft = DeckIsland.ModuleMotion;

namespace DeckIsland.Timers;

// Stopwatch readout: a stopwatch glyph whose hand ticks once a second, MM:SS in tabular figures and the
// hundredths smaller and quieter, so the fast digits never compete with the time itself. Digits step, they do not roll.
internal sealed class StopwatchReadout : StackPanel
{
    private readonly TextBlock _main, _fraction;
    private readonly Path _face, _hand;
    private readonly RotateTransform _sweep = new(0, 12, 14);
    private string _color = "";

    internal StopwatchReadout(double size, bool glyph = true)
    {
        Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center;
        _face = new Path { Data = Geometry.Parse("M 19.5,14 A 7.5,7.5 0 1 1 4.5,14 A 7.5,7.5 0 1 1 19.5,14 M 10,2.5 H 14 M 12,2.5 V 6.5"),
            StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        _hand = new Path { Data = Geometry.Parse("M 12,14 V 9.5"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = _sweep };
        if (glyph) Children.Add(new Viewbox { Width = size * .85, Height = size * .85, Margin = new Thickness(0, 0, size * .25, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 24, Height = 24, Children = { _face, _hand } } });
        _main = Figures(size); _fraction = Figures(size * .6); _fraction.Opacity = .6; _fraction.Margin = new Thickness(1, 0, 0, size * .1);
        _fraction.VerticalAlignment = VerticalAlignment.Bottom;
        Children.Add(_main); Children.Add(_fraction);
    }

    internal void Show(double seconds, string color)
    {
        seconds = double.IsFinite(seconds) ? Math.Max(0, seconds) : 0;
        long whole = (long)Math.Floor(seconds);
        _main.Text = whole >= 3600 ? $"{whole / 3600}:{whole / 60 % 60:00}:{whole % 60:00}" : $"{whole / 60:00}:{whole % 60:00}";
        _fraction.Text = $".{(int)((seconds - whole) * 100) % 100:00}";
        _sweep.Angle = whole % 60 * 6;
        if (_color != color)
        {
            _color = color; var brush = UI.Brush(color);
            _main.Foreground = _fraction.Foreground = _face.Stroke = _hand.Stroke = brush;
        }
        System.Windows.Automation.AutomationProperties.SetName(this, _main.Text);
    }

    internal static TextBlock Figures(double size)
    {
        var text = new TextBlock { FontFamily = UI.PanelFont, FontSize = size, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Documents.Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
        return text;
    }
}

// Countdown readout: hours (when needed), minutes and seconds as tinted tiles with small labels;
// a tile whose number changes drops the new value into place.
internal sealed class CountdownTiles : StackPanel
{
    private readonly (Border Tile, TextBlock Number, TextBlock Label, TranslateTransform Drop)[] _tiles;
    private readonly double _size;
    private string _color = "";
    // The page keeps the three tiles in place so the readout does not change width; the strip drops the hours when they are zero.
    internal bool AlwaysHours { get; init; }

    // tileWidth and gap are in multiples of the number's size.
    internal CountdownTiles(double size, double tileWidth = 2.1, double gap = .15)
    {
        _size = size; Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center;
        _tiles = new[] { Loc.T("时", "HRS"), Loc.T("分", "MIN"), Loc.T("秒", "SEC") }.Select(label =>
        {
            var drop = new TranslateTransform();
            var number = StopwatchReadout.Figures(size); number.HorizontalAlignment = HorizontalAlignment.Center; number.RenderTransform = drop;
            var caption = new TextBlock { Text = label, FontFamily = UI.PanelFont, FontSize = Math.Max(8, size * .38), FontWeight = FontWeights.SemiBold,
                Opacity = .7, HorizontalAlignment = HorizontalAlignment.Center };
            var tile = new Border { CornerRadius = new CornerRadius(size * .3), BorderThickness = new Thickness(1), Margin = new Thickness(size * gap, 0, 0, 0),
                Padding = new Thickness(size * .3, size * .1, size * .3, size * .12), MinWidth = size * tileWidth, ClipToBounds = true,
                Child = new StackPanel { Children = { number, caption } } };
            Children.Add(tile);
            return (tile, number, caption, drop);
        }).ToArray();
    }

    internal void Show(double seconds, string color)
    {
        long left = (long)Math.Ceiling(double.IsFinite(seconds) ? Math.Max(0, seconds) : 0);
        bool hours = left >= 3600 || AlwaysHours;
        _tiles[0].Tile.Visibility = hours ? Visibility.Visible : Visibility.Collapsed;
        Set(0, $"{left / 3600:00}"); Set(1, $"{left / 60 % 60:00}"); Set(2, $"{left % 60:00}");
        if (_color != color)
        {
            _color = color; var ink = UI.Brush(color);
            foreach (var (tile, number, label, _) in _tiles)
            {
                number.Foreground = label.Foreground = ink;
                tile.Background = UI.Brush(TimerVisuals.Tint(color, 0x1F)); tile.BorderBrush = UI.Brush(TimerVisuals.Tint(color, 0x38));
            }
        }
        System.Windows.Automation.AutomationProperties.SetName(this, TimerSession.Format(left));
    }

    private void Set(int at, string value)
    {
        var (_, number, _, drop) = _tiles[at];
        if (number.Text == value) return;
        bool animate = number.Text.Length > 0 && Soft.Enabled && IsVisible;
        number.Text = value;
        if (!animate) return;
        var ease = new BackEase { Amplitude = .3, EasingMode = EasingMode.EaseOut };
        drop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-_size * .6, 0, TimeSpan.FromMilliseconds(350)) { EasingFunction = ease });
        number.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
    }
}
