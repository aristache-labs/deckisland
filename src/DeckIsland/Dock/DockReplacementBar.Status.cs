using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The status item (Step 20), after Crest's Status.tsx and StatusGlyphs.tsx: the network, the volume and the battery as one button in a
// pill, each glyph left out while it has nothing to say, in the style Settings → Dock picks for each. A click opens Quick Settings.
// The glyphs are drawn on a 16-unit box, as Crest's; the item redraws in place when the status changes (UpdateStatus).
internal sealed partial class DockReplacementBar
{
    private DockStatusState? _status;
    private Border? _statusFace;
    private Button? _statusButton;
    private const double Dim = 0.35, FigureGap = 4;

    // The preview's, and the live bar's until its first read.
    private static readonly DockStatusState SampleStatus = new(new(true, 64, false, false, false), new(DockNetKind.Wireless, true, 4, "Wi-Fi"), new(50, false));

    private FrameworkElement StatusItem()
    {
        bool pill = !_tiles;
        var (h, pad) = DockReplacementStatus.Pill(Height);
        _statusFace = new Border
        {
            Height = pill ? h : Height, Padding = new Thickness(pill ? pad : 8, 0, pill ? pad : 8, 0), VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(pill ? h / 2.0 : 0),
            Background = !pill ? null : _highContrast ? SystemColors.WindowBrush : MediaFill(0.15),
        };
        FillStatus();
        _statusButton = BarButton(DockReplacementStatus.Name(_status ?? SampleStatus, Loc.T), _statusFace);
        return _tiles ? Surface(_statusButton, TileRadius()) : _statusButton;
    }

    /// <summary>The status changed: the item draws its glyphs again, and an open Quick Settings its tiles.</summary>
    public void UpdateStatus(DockStatusState status)
    {
        _status = status;
        if (_statusFace is null) return;
        FillStatus();
        if (_statusButton is not null) AutomationProperties.SetName(_statusButton, DockReplacementStatus.Name(status, Loc.T));
        if (Panel.OpenKey == "status") _quickRefresh?.Invoke();
    }

    private void FillStatus()
    {
        var s = _status ?? SampleStatus;
        // With the Battery widget on the bar the battery is left out here.
        bool widget = _settings.Zones.Left.Concat(_settings.Zones.Center).Concat(_settings.Zones.Right).Contains("battery");
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        double size = DockReplacementTray.IconSize(_icon);
        int gap = DockReplacementStatus.GlyphGap(!_tiles);
        var style = _settings.StatusIcons;
        void Add(FrameworkElement part) { if (row.Children.Count > 0) part.Margin = new Thickness(gap, 0, 0, 0); row.Children.Add(part); }
        // What an app uses now, in the accent as Windows draws it; with the Privacy indicators button on the bar they are left out here.
        if (!DockReplacementItems.OnBar(_settings.Zones, DockReplacementItems.WindowsPrefix + "privacy"))
        {
            if (s.Privacy.Location)
            {
                var arrow = Stroke("M14,2 L2,7 L7.5,8.5 L9,14 Z", width: 1.4);
                if (!_highContrast) arrow.Stroke = QuickAccent;
                Add(Box(size, 16, arrow));
            }
            if (s.Privacy.Mic) Add(Glyph("\uE720", size, QuickAccent));
            if (s.Privacy.Camera) Add(Glyph("\uE714", size, QuickAccent));
        }
        if (s.Network is { } n) Add(Part("net", NetGlyph(style.Network, DockReplacementStatus.NetGlyph(n), size)));
        if (DockReplacementStatus.SoundGlyph(s.Sound) is { } sound) Add(Part("sound", SoundGlyph(style.Sound, sound, size)));
        if (!widget && s.Power is { } p && DockReplacementStatus.BatteryTone(p) is { } tone)
        {
            var group = new StackPanel { Orientation = Orientation.Horizontal, Tag = "power" };
            group.Children.Add(BatteryGlyph(style.Battery, p, tone, size));
            if (_settings.BatteryPercentage && p.Percent is { } percent)
                group.Children.Add(new TextBlock
                {
                    Text = $"{percent}%", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _ink, Margin = new Thickness(FigureGap, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center, Typography = { NumeralAlignment = FontNumeralAlignment.Tabular },
                });
            Add(group);
        }
        _statusFace!.Child = row;
        var used = DockReplacementStatus.PrivacyWords(s, Loc.T);
        _statusFace.ToolTip = used.Count > 0 ? string.Join("\n", used) : null;
        _statusFace.Visibility = row.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static FrameworkElement Part(string tag, FrameworkElement glyph) { glyph.Tag = tag; return glyph; }

    /// <summary>What Windows' own tray offers for the icon under the pointer; none between or beside them.</summary>
    public (string Header, Action? Click)[] StatusRows()
    {
        if (_statusFace?.Child is not StackPanel row) return [];
        double reach = DockReplacementStatus.GlyphGap(!_tiles) / 2.0;
        var under = row.Children.OfType<FrameworkElement>().FirstOrDefault(part => Mouse.GetPosition(part).X is var x && x >= -reach && x < part.ActualWidth + reach);
        return under?.Tag switch
        {
            "net" => [(Loc.T("诊断网络问题", "Diagnose network problems"), QuickSystem.DiagnoseNetwork), (Loc.T("执行速度测试", "Perform speed test"), QuickSystem.SpeedTest),
                (Loc.T("网络和 Internet 设置", "Network and Internet settings"), () => QuickSystem.OpenSettings("network"))],
            "sound" => [(Loc.T("排查声音问题", "Troubleshoot sound problems"), QuickSystem.TroubleshootSound), (Loc.T("打开音量合成器", "Open volume mixer"), () => QuickSystem.OpenSettings("apps-volume")),
                (Loc.T("声音设置", "Sound settings"), () => QuickSystem.OpenSettings("sound"))],
            "power" => [(Loc.T("电源和睡眠设置", "Power and sleep settings"), () => QuickSystem.OpenSettings("powersleep"))],
            _ => [],
        };
    }

    // --- Glyphs, on a box 16 units tall ---

    private static readonly (Brush OnDark, Brush OnLight) BatteryGreen = (UI.Brush("#30D158"), UI.Brush("#248A3D")), BatteryYellow = (UI.Brush("#FFD60A"), UI.Brush("#B88600")), BatteryRed = (UI.Brush("#FF453A"), UI.Brush("#D70015"));

    private Brush? BatteryTint(DockBatteryTone tone) => _highContrast ? null : tone switch
    {
        DockBatteryTone.Charging => OnBar(BatteryGreen),
        DockBatteryTone.Saver => OnBar(BatteryYellow),
        DockBatteryTone.Low => OnBar(BatteryRed),
        _ => null,
    };

    private FrameworkElement Box(double size, double width, params UIElement[] parts)
    {
        var canvas = new Canvas { Width = width, Height = 16 };
        foreach (var part in parts) canvas.Children.Add(part);
        return new Viewbox { Width = Math.Ceiling(size * width / 16), Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
    }

    private Path Fill(string data, double opacity = 1, Brush? brush = null) =>
        new() { Data = Geometry.Parse(data), Fill = brush ?? _ink, Opacity = opacity };

    private Path Stroke(string data, double opacity = 1, double width = 2) =>
        new() { Data = Geometry.Parse(data), Stroke = _ink, StrokeThickness = width, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Opacity = opacity };

    private static Rectangle Bar(double x, double y, double w, double h, double r, Brush fill, double opacity = 1)
    {
        var rect = new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = fill, Opacity = opacity };
        Canvas.SetLeft(rect, x); Canvas.SetTop(rect, y);
        return rect;
    }

    // A point at `degrees` clockwise from straight up, `r` from (cx, cy).
    private static string At(double cx, double cy, double r, double degrees)
    {
        double a = degrees * Math.PI / 180;
        return FormattableString.Invariant($"{cx + r * Math.Sin(a):0.###},{cy - r * Math.Cos(a):0.###}");
    }

    private static string Arc(double cx, double cy, double r, double from, double to) =>
        FormattableString.Invariant($"M{At(cx, cy, r, from)} A{r},{r} 0 0 1 {At(cx, cy, r, to)}");

    private static string Sector(double cx, double cy, double r, double from, double to) =>
        FormattableString.Invariant($"M{cx},{cy} L{At(cx, cy, r, from)} A{r},{r} 0 0 1 {At(cx, cy, r, to)} Z");

    private static string Band(double cx, double cy, double inner, double outer, double from, double to) =>
        FormattableString.Invariant($"M{At(cx, cy, inner, from)} L{At(cx, cy, outer, from)} A{outer},{outer} 0 0 1 {At(cx, cy, outer, to)} L{At(cx, cy, inner, to)} A{inner},{inner} 0 0 0 {At(cx, cy, inner, from)} Z");

    private const string Speaker = "M1,6 L3,6 L6,3 L6,13 L3,10 L1,10 Z", Slash = "M2.5,2.5 L13.5,13.5";

    private FrameworkElement NetGlyph(DockStatusStyle style, DockNetGlyph g, double size)
    {
        bool linked = g is DockNetGlyph.Wifi0 or DockNetGlyph.Wifi1 or DockNetGlyph.Wifi2 or DockNetGlyph.Wifi3;
        int lit = DockReplacementStatus.WifiBars(g);
        if (style == DockStatusStyle.Icons || g is DockNetGlyph.Wired or DockNetGlyph.Offline)
        {
            string glyph = g switch { DockNetGlyph.Wired => "", DockNetGlyph.Offline => "", DockNetGlyph.WifiOff => "", _ => "" };
            var text = Glyph(glyph, size);
            text.Opacity = g == DockNetGlyph.WifiUnlinked ? Dim : 1;
            return text;
        }
        var parts = new List<UIElement>();
        if (style == DockStatusStyle.Cells)
            for (int i = 0; i < 4; i++) parts.Add(Bar(1 + i * 3.75, 14 - (i + 1) * 3, 2.5, (i + 1) * 3, 1, _ink, i < lit ? 1 : Dim));
        else if (style == DockStatusStyle.Windows)
        {
            parts.Add(Fill(Sector(8, 14.5, 3.5, -40, 40), linked ? 1 : Dim));
            double[] radii = [5.5, 8.5, 11.5];
            for (int i = 0; i < 3; i++) parts.Add(Stroke(Arc(8, 14.5, radii[i], -40, 40), linked && i < lit - 1 ? 1 : Dim));
        }
        else
        {
            // iPhone and Mac: a filled fan of three bands over its point.
            parts.Add(Fill(Sector(8, 14, 3.2, -45, 45), linked ? 1 : Dim));
            parts.Add(Fill(Band(8, 14, 5, 8, -45, 45), linked && lit >= 2 ? 1 : Dim));
            parts.Add(Fill(Band(8, 14, 9.8, 12.8, -45, 45), linked && lit >= 3 ? 1 : Dim));
        }
        if (g == DockNetGlyph.WifiOff) parts.Add(Stroke(Slash));
        return Box(size, 16, [.. parts]);
    }

    private FrameworkElement SoundGlyph(DockStatusStyle style, DockSoundGlyph g, double size)
    {
        if (style == DockStatusStyle.Icons)
            return Glyph(g switch { DockSoundGlyph.Muted => "", DockSoundGlyph.Low => "", DockSoundGlyph.Mid => "", _ => "" }, size);
        int waves = (int)g;
        var parts = new List<UIElement> { Fill(Speaker) };
        if (style == DockStatusStyle.Cells)
            for (int i = 0; i < 3; i++) parts.Add(Bar(8 + i * 2.75, 8 - (i + 2) * 1.25, 1.75, (i + 2) * 2.5, 0.875, _ink, i < waves ? 1 : Dim));
        else
        {
            double[] radii = [4.2, 6.4, 8.6];
            for (int i = 0; i < waves; i++) parts.Add(Stroke(Arc(4, 8, radii[i], 55, 125), 1, style == DockStatusStyle.Apple ? 1.3 : 1.45));
            if (g == DockSoundGlyph.Muted) parts.Add(Stroke("M9,5.5 L14,10.5 M14,5.5 L9,10.5"));
        }
        // The speaker is drawn 10 units tall; scaled to stand as tall as the Wi-Fi fan beside it.
        var drawn = new Canvas { RenderTransform = new ScaleTransform(1.3, 1.3, 0, 8) };
        foreach (var part in parts) drawn.Children.Add(part);
        return Box(size, 18, drawn);
    }

    private FrameworkElement BatteryGlyph(DockStatusStyle style, DockPowerState p, DockBatteryTone tone, double size)
    {
        var tint = BatteryTint(tone);
        var fill = tint ?? _ink;
        double share = Math.Clamp(p.Percent ?? 100, 0, 100);
        if (style == DockStatusStyle.Icons)
        {
            return Glyph(DockReplacementStatus.BatteryIcon(p.Percent, p.Charging).ToString(), size * 1.25, tint); // the font's battery is a flat shape in a square
        }
        double width = 16 * DockReplacementStatus.BatteryRatio(style);
        var parts = new List<UIElement>();
        if (style == DockStatusStyle.Cells)
        {
            int lit = p.Percent is null ? 5 : Math.Clamp((int)Math.Ceiling(share * 5 / 100), 0, 5);
            parts.Add(new Rectangle { Width = 21.5, Height = 10.5, RadiusX = 2.5, RadiusY = 2.5, Stroke = _ink, StrokeThickness = 1.5, Opacity = 0.5 });
            Canvas.SetLeft(parts[^1], 0.75); Canvas.SetTop(parts[^1], 2.75);
            parts.Add(Bar(23.5, 6, 2, 4, 1, _ink, 0.5));
            for (int i = 0; i < 5; i++) parts.Add(Bar(2.5 + i * 3.7, 4.5, 3.2, 7, 1, fill, i < lit ? 1 : Dim));
        }
        else if (style == DockStatusStyle.Windows)
        {
            double w = Math.Round(share * 20 / 100);
            if (w > 0) parts.Add(Bar(1, 2, w, 12, 1, fill));
            if (w < 20) parts.Add(Bar(1 + w, 2, 20 - w, 12, 1, _ink, Dim));
            parts.Add(p.Charging ? Fill("M26.5,2 L25.5,8 L27,8 L22.5,14 L23.5,8 L22,8 Z", 1, fill) : Bar(22, 5, 2, 6, 0.5, _ink, share >= 100 ? 1 : Dim));
        }
        else
        {
            // iPhone and Mac: an outlined capsule filled as far as the charge, its nub, a bolt over it while charging.
            parts.Add(new Rectangle { Width = 22, Height = 11, RadiusX = 3.2, RadiusY = 3.2, Stroke = _ink, StrokeThickness = 1, Opacity = 0.45 });
            Canvas.SetLeft(parts[^1], 0.5); Canvas.SetTop(parts[^1], 2.5);
            parts.Add(Bar(23.2, 6, 1.8, 4, 0.9, _ink, 0.45));
            double w = Math.Max(share > 0 ? 2 : 0, 19 * share / 100);
            if (w > 0) parts.Add(Bar(2, 4, w, 8, 1.8, fill));
            if (p.Charging) parts.Add(Fill("M12.5,3.5 L8,9 L11,9 L10,12.5 L14.5,7 L11.5,7 Z", 1, _ink));
        }
        return Box(size, width, [.. parts]);
    }
}
