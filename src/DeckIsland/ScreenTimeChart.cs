using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

internal enum ScreenTimeColumnKind { Recorded, Partial, Missing, Zero, Future }

// One column of the Screen Time chart: an hour of a day or one calendar day. Seconds is the tracked time (null without a record),
// Prior the compared period's (null when not compared or not recorded); Opens is the day a click or Enter opens.
internal sealed record ScreenTimeColumn(string Tick, string Title, int? Seconds, int? Prior, ScreenTimeColumnKind Kind, string Note,
    string PriorTitle, DateOnly? Opens, string? Month);

// Slim columns on one scale, after Agent Speed's History: a low-contrast grid, softly rounded tops, a month divider. The pointer
// anywhere over the plot or its date axis picks the nearest column by X; arrow keys do the same. The chosen column gets a faint
// highlight and a small tooltip held inside the plot, which fades in and out briefly (and not at all without animations).
internal sealed class ScreenTimeChart : FrameworkElement
{
    private const double Left = 42, Right = 4, Top = 18, Bottom = 20, TipWidth = 196;

    public static readonly DependencyProperty TipOpacityProperty = DependencyProperty.Register(nameof(TipOpacity), typeof(double), typeof(ScreenTimeChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double TipOpacity { get => (double)GetValue(TipOpacityProperty); set => SetValue(TipOpacityProperty, value); }

    private readonly ScreenTimeColumn[] _columns;
    private readonly int _maximum;
    private readonly string[] _labels;
    private readonly bool _compare, _hourly;
    private readonly PanelLook _look;
    private readonly Func<int, string> _duration;
    private readonly Action<DateOnly>? _open;
    private int _selected = -1;
    private bool _shown, _keyboard;
    private string? _name;

    public ScreenTimeChart(ScreenTimeColumn[] columns, int maximum, string[] labels, bool compare, bool hourly, PanelLook look,
        Func<int, string> duration, Action<DateOnly>? open)
    {
        _columns = columns;
        _maximum = Math.Max(1, maximum);
        _labels = labels;
        _compare = compare;
        _hourly = hourly;
        _look = look;
        _duration = duration;
        _open = open;
        Focusable = true;
        FocusVisualStyle = null;
        SnapsToDevicePixels = true;
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private double Slot => Math.Max(1, (ActualWidth - Left - Right) / Math.Max(1, _columns.Length));
    private double Plot => Math.Max(10, ActualHeight - Top - Bottom);
    private int IndexAt(double x) => Math.Clamp((int)Math.Floor((x - Left) / Slot), 0, _columns.Length - 1);
    private int LastAvailable => Array.FindLastIndex(_columns, column => column.Kind != ScreenTimeColumnKind.Future) is var i and >= 0 ? i : _columns.Length - 1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_columns.Length > 0) Select(IndexAt(e.GetPosition(this).X));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!(IsKeyboardFocused && _keyboard)) Hide();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _keyboard = false;
        Focus();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_columns.Length == 0) return;
        Select(IndexAt(e.GetPosition(this).X));
        OpenSelected();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_columns.Length == 0) return;
        int from = _shown && _selected >= 0 ? _selected : LastAvailable;
        int? to = e.Key switch
        {
            Key.Left => _shown ? from - 1 : from,
            Key.Right => _shown ? from + 1 : from,
            Key.Home => 0,
            Key.End => LastAvailable,
            _ => null
        };
        if (to is { } index)
        {
            _keyboard = true;
            Select(Math.Clamp(index, 0, _columns.Length - 1));
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Space && _shown) { OpenSelected(); e.Handled = true; }
        else if (e.Key == Key.Escape && _shown) { Hide(); e.Handled = true; }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        _keyboard = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
        if (_keyboard && _columns.Length > 0) Select(_shown && _selected >= 0 ? _selected : LastAvailable);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        _keyboard = false;
        if (!IsMouseOver) Hide();
        InvalidateVisual();
    }

    private void OpenSelected()
    {
        if (_open is not null && _selected >= 0 && _columns[_selected].Opens is { } day) _open(day);
    }

    private void Select(int index)
    {
        bool changed = index != _selected || !_shown;
        _selected = index;
        if (!_shown) { _shown = true; Fade(1); }
        InvalidateVisual();
        if (!changed) return;
        _name ??= AutomationProperties.GetName(this);
        AutomationProperties.SetName(this, Describe(_columns[index]));
        // Announced for keyboard moves only: a pointer sweeping the plot would flood a screen reader.
        if (_keyboard && IsKeyboardFocused)
            (UIElementAutomationPeer.FromElement(this) ?? UIElementAutomationPeer.CreatePeerForElement(this))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void Hide()
    {
        if (!_shown) return;
        _shown = false;
        Fade(0);
        if (_name is not null) AutomationProperties.SetName(this, _name);
    }

    private void Fade(double to)
    {
        if (Soft.At(this)) BeginAnimation(TipOpacityProperty, Soft.Fade(TipOpacity, to, 120));
        else { BeginAnimation(TipOpacityProperty, null); TipOpacity = to; }
    }

    private (string Value, string Note) Reading(ScreenTimeColumn column) => column.Kind switch
    {
        ScreenTimeColumnKind.Missing => (Loc.T("无记录", "No record"), ""),
        ScreenTimeColumnKind.Future => ("—", Loc.T("稍后", "later today")),
        ScreenTimeColumnKind.Zero => (_duration(0), _hourly ? "" : Loc.T("已记录", "recorded")),
        _ => (_duration(column.Seconds ?? 0), column.Note)
    };

    private bool Compared(ScreenTimeColumn column) => _compare && column.Kind is not (ScreenTimeColumnKind.Missing or ScreenTimeColumnKind.Future)
        && !(column.Kind == ScreenTimeColumnKind.Partial && (_hourly || column.Prior is null));

    private string Delta(ScreenTimeColumn column)
    {
        if (column.Prior is not { } prior || column.Seconds is not { } seconds) return "";
        int minutes = (int)Math.Round((seconds - prior) / 60.0);
        return minutes == 0 ? Loc.T("相同", "No change") : (minutes > 0 ? "+" : "−") + _duration(Math.Abs(minutes) * 60);
    }

    private string Describe(ScreenTimeColumn column)
    {
        var (value, note) = Reading(column);
        string text = $"{column.Title}, {value}" + (note.Length > 0 ? $", {note}" : "");
        if (Compared(column))
            text += $"; {column.PriorTitle}, " + (column.Prior is { } prior ? _duration(prior) : Loc.T("无记录", "no record"))
                + (Delta(column) is { Length: > 0 } delta ? $", {delta}" : "");
        return text;
    }

    private static double Snap(double value, double ppd) => (Math.Round(value * ppd - .5) + .5) / ppd;

    private static FormattedText Text(string text, double size, Brush brush, double ppd, bool strong = false, double width = 0)
    {
        var face = Fonts.Face(UiFontRole.Panel, strong ? FontWeights.SemiBold : FontWeights.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush, ppd);
        if (width > 0) { formatted.MaxTextWidth = width; formatted.MaxLineCount = 1; formatted.Trimming = TextTrimming.CharacterEllipsis; }
        return formatted;
    }

    private static Brush Tint(string hex, byte alpha)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        color.A = alpha;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    // A column with softly rounded top corners and a square foot on the baseline.
    private static void Column(DrawingContext dc, Rect rect, Brush? fill, Pen? outline)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        double r = Math.Min(3, Math.Min(rect.Width / 2, rect.Height));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(rect.Left, rect.Bottom), true, outline is null);
            g.LineTo(new Point(rect.Left, rect.Top + r), true, false);
            g.ArcTo(new Point(rect.Left + r, rect.Top), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(rect.Right - r, rect.Top), true, false);
            g.ArcTo(new Point(rect.Right, rect.Top + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(rect.Right, rect.Bottom), true, false);
        }
        geometry.Freeze();
        dc.DrawGeometry(fill, outline, geometry);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < Left + Right + 20 || h < Top + Bottom + 20 || _columns.Length == 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double plot = Plot, slot = Slot, baseline = Top + plot, right = w - Right;
        var secondary = UI.Brush(_look.Secondary);
        var primary = UI.Brush(_look.Primary);
        string mintHex = _look.HighContrast ? _look.Accent : _look.Readable(ScreenTimeView.Mint);
        string lavenderHex = _look.HighContrast ? _look.Secondary : _look.Readable(ScreenTimeView.Lavender);
        var mint = UI.Brush(mintHex);
        var lavender = UI.Brush(lavenderHex);
        var grid = new Pen(UI.Brush(_look.Hairline), 1);
        grid.Freeze();

        for (int tick = 0; tick < _labels.Length; tick++)
        {
            double y = Snap(Top + plot * (1 - (double)tick / (_labels.Length - 1)), ppd);
            dc.DrawLine(grid, new Point(Left, y), new Point(right, y));
            var label = Text(_labels[tick], 11, secondary, ppd);
            dc.DrawText(label, new Point(Left - 8 - label.Width, y - label.Height / 2));
        }

        for (int i = 0; i < _columns.Length; i++)
        {
            if (_columns[i].Month is not { } month) continue;
            double x = Left + i * slot;
            if (i > 0) dc.DrawLine(grid, new Point(Snap(x, ppd), 2), new Point(Snap(x, ppd), baseline + Bottom - 2));
            dc.DrawText(Text(month, 11, secondary, ppd, true), new Point(x + (i > 0 ? 5 : 1), 0));
        }

        double opacity = TipOpacity;
        bool showing = _selected >= 0 && _selected < _columns.Length && opacity > 0;
        if (showing)
        {
            dc.PushOpacity(opacity);
            dc.DrawRoundedRectangle(UI.Brush(_look.Fill), null, new Rect(Left + _selected * slot + 1, Top - 4, Math.Max(1, slot - 2), plot + 4), 4, 4);
            dc.Pop();
        }

        double width = _compare ? Math.Min(slot * .3, _hourly ? 7 : 12)
            : Math.Min(slot * .56, _hourly ? 12 : _columns.Length <= 7 ? 26 : 16);
        var partialFill = Tint(mintHex, 70);
        var partialLine = new Pen(mint, 1.2) { DashStyle = new DashStyle([2.5, 2], 0) };
        partialLine.Freeze();
        var missingLine = new Pen(secondary, 1.5) { DashStyle = new DashStyle([1.5, 1.5], 0) };
        missingLine.Freeze();
        double BarHeight(int seconds) => Math.Clamp(seconds / (double)_maximum * plot, 2, plot);
        for (int i = 0; i < _columns.Length; i++)
        {
            var column = _columns[i];
            double center = Left + (i + .5) * slot;
            switch (column.Kind)
            {
                case ScreenTimeColumnKind.Future:
                    continue;
                case ScreenTimeColumnKind.Missing:
                    dc.DrawLine(missingLine, new Point(center - Math.Max(3, width / 2), baseline - 1), new Point(center + Math.Max(3, width / 2), baseline - 1));
                    continue;
                case ScreenTimeColumnKind.Zero when !_hourly:
                    dc.DrawRoundedRectangle(secondary, null, new Rect(center - 1.5, baseline - 3, 3, 3), 1.5, 1.5);
                    continue;
            }
            double mainLeft = _compare ? center + 1 : center - width / 2;
            if (_compare && column.Prior is { } prior && prior > 0)
                Column(dc, new Rect(center - 1 - width, baseline - BarHeight(prior), width, BarHeight(prior)), lavender, null);
            if (column.Seconds is not { } seconds || seconds <= 0) continue;
            var rect = new Rect(mainLeft, baseline - BarHeight(seconds), width, BarHeight(seconds));
            if (column.Kind == ScreenTimeColumnKind.Partial) Column(dc, rect, partialFill, partialLine);
            else Column(dc, rect, mint, null);
        }

        double widest = _columns.Max(column => column.Tick.Length == 0 ? 0 : Text(column.Tick, 11, secondary, ppd).Width);
        int every = Math.Max(1, (int)Math.Ceiling((widest + 6) / slot));
        if (_hourly) every = new[] { 1, 2, 3, 4, 6, 12 }.FirstOrDefault(step => step >= every, 12);
        for (int i = 0; i < _columns.Length; i++)
        {
            bool chosen = showing && i == _selected;
            if (_columns[i].Tick.Length == 0 || i % every != 0 && !chosen) continue;
            if (!chosen && showing && Math.Abs(i - _selected) * slot < widest + 4) continue;
            var label = Text(_columns[i].Tick, 11, chosen ? primary : secondary, ppd, chosen);
            double x = Math.Clamp(Left + (i + .5) * slot - label.Width / 2, 0, Math.Max(0, w - label.Width));
            dc.DrawText(label, new Point(x, baseline + 5));
        }

        if (IsKeyboardFocused && _keyboard)
        {
            var ring = new Pen(primary, 1);
            ring.Freeze();
            dc.DrawRoundedRectangle(null, ring, new Rect(Left - 5, Top - 7, right - Left + 8, plot + Bottom + 6), 6, 6);
        }

        if (showing) DrawTip(dc, ppd, opacity, slot, mint, partialFill, lavender, secondary, primary);
    }

    private void DrawTip(DrawingContext dc, double ppd, double opacity, double slot, Brush mint, Brush partial, Brush lavender, Brush secondary, Brush primary)
    {
        var column = _columns[_selected];
        var (value, note) = Reading(column);
        const double pad = 10, swatch = 8, gap = 6;
        double inner = TipWidth - pad * 2;
        var title = Text(column.Title, 11, secondary, ppd, width: inner);
        var main = Text(value, 13, primary, ppd, true);
        var mainNote = Text(note, 11, secondary, ppd, width: Math.Max(1, inner - swatch - gap - main.Width - gap));
        bool compared = Compared(column);
        FormattedText? priorValue = null, priorTitle = null, delta = null;
        if (compared)
        {
            priorValue = Text(column.Prior is { } prior ? _duration(prior) : Loc.T("无记录", "No record"), 12, primary, ppd);
            priorTitle = Text(column.PriorTitle, 11, secondary, ppd, width: Math.Max(1, inner - swatch - gap - priorValue.Width - gap));
            if (Delta(column) is { Length: > 0 } change) delta = Text(change, 11, secondary, ppd, width: inner);
        }
        double height = pad + title.Height + 3 + main.Height + (compared ? 3 + priorValue!.Height : 0) + (delta is null ? 0 : 2 + delta.Height) + pad - 2;
        double center = Left + (_selected + .5) * slot;
        double x = Math.Clamp(center - TipWidth / 2, 0, Math.Max(0, ActualWidth - TipWidth));
        double y = Top - 2;
        var surface = _look.ColorOf("popup");
        surface.A = 255;
        dc.PushOpacity(opacity);
        dc.DrawRoundedRectangle(new SolidColorBrush(surface), new Pen(UI.Brush(_look.Hex("popupBorder")), 1), new Rect(x, y, TipWidth, height), 7, 7);
        double line = y + pad - 1;
        dc.DrawText(title, new Point(x + pad, line));
        line += title.Height + 3;
        var mark = column.Kind is ScreenTimeColumnKind.Missing or ScreenTimeColumnKind.Future ? null : column.Kind == ScreenTimeColumnKind.Partial ? partial : mint;
        double markY = line + (main.Height - swatch) / 2;
        dc.DrawRoundedRectangle(mark, mark is null ? new Pen(secondary, 1) : null, new Rect(x + pad + .5, markY + .5, swatch - 1, swatch - 1), 2, 2);
        dc.DrawText(main, new Point(x + pad + swatch + gap, line));
        dc.DrawText(mainNote, new Point(x + pad + swatch + gap + main.Width + gap, line + (main.Height - mainNote.Height) / 2 + 1));
        line += main.Height;
        if (compared)
        {
            line += 3;
            dc.DrawRoundedRectangle(lavender, null, new Rect(x + pad + .5, line + (priorValue!.Height - swatch) / 2 + .5, swatch - 1, swatch - 1), 2, 2);
            dc.DrawText(priorValue, new Point(x + pad + swatch + gap, line));
            dc.DrawText(priorTitle!, new Point(x + pad + swatch + gap + priorValue.Width + gap, line + (priorValue.Height - priorTitle!.Height) / 2 + 1));
            line += priorValue.Height;
            if (delta is not null) dc.DrawText(delta, new Point(x + pad + swatch + gap, line + 2));
        }
        dc.Pop();
    }
}
