using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using ManagedShell.WindowsTray;

namespace DeckIsland;

/// <summary>The tray's icons for a bar, and how to save which stay on it (TrayShown) and the panel's order (TrayHidden).</summary>
internal sealed record DockBarTray(IReadOnlyList<(DockTrayIcon Info, NotifyIcon Icon)> Icons, Action<List<string>, List<string>> Save);

// The notification area (Step 19), after Crest's Tray: each icon kept visible as a button of its own, then the ^ button, which opens
// the others in the bar's panel. A click, double click, right or middle click reaches the icon's app as from Windows' tray, with the
// box it is drawn in; resting on an icon 400 ms tells its app, as Windows' tray does. A press that moves drags the icon: along the tray
// it moves there, onto ^ it goes to the panel, into the panel it goes to that cell, and from the panel onto the tray it stays visible.
internal sealed partial class DockReplacementBar
{
    private const string TrayFormat = "DeckIsland.TrayIcon";
    private static readonly TimeSpan TrayRest = TimeSpan.FromMilliseconds(400);
    private static readonly object TrayMark = new();
    private readonly DockBarTray? _tray;
    private List<DockTrayIcon> _trayVisible = [], _trayHidden = [];
    private Button? _trayCaret;
    private Point _trayPressAt;
    private bool _trayDragged;

    private int TrayGlyph => DockReplacementTray.IconSize(_icon);

    private FrameworkElement TrayItem()
    {
        int? width = _tiles ? null : TrayGlyph + 16;
        if (_tray is null)
            return Slot(Loc.T("通知区域", "Notification area"), Glyph(_settings.Edge == DockEdge.Top ? "" : "", _icon / 2.0), width: width);
        (_trayVisible, _trayHidden) = DockReplacementTray.Split(_tray.Icons.Select(i => i.Info).ToList(), _settings.TrayShown, _settings.TrayHidden);
        var row = new StackPanel { Orientation = Orientation.Horizontal, AllowDrop = true, Background = Brushes.Transparent };
        for (int i = 0; i < _trayVisible.Count; i++)
        {
            var element = TrayButton(_trayVisible[i], width, inPanel: false);
            int slot = i;
            DropTo(element, id => KeepTray(id, slot));
            row.Children.Add(element);
        }
        var caret = Slot(Loc.T("显示隐藏的图标", "Show hidden icons"), Glyph(_settings.Edge == DockEdge.Top ? "" : "", TrayGlyph * 0.75), width: width);
        _trayCaret = ButtonOf(caret);
        // Enter or Space on ^; a mouse click comes as the tray item's click (ItemClicked "tray").
        if (_trayCaret is not null) _trayCaret.Click += (_, _) => ToggleTray();
        // Onto ^ from the tray: hidden. Elsewhere on the tray (the gap before ^): kept at the end.
        DropTo(caret, id => { if (_trayVisible.Any(v => v.Id == id)) HideTray(id, _trayHidden.Count); });
        DropTo(row, id => KeepTray(id, _trayVisible.Count));
        row.Children.Add(caret);
        return row;
    }

    /// <summary>^ (a click, Enter, Win+B then Enter): the hidden icons in the bar's panel; again, it closes.</summary>
    public void ToggleTray()
    {
        if (_tray is null || _trayCaret is null) return;
        int glyph = TrayGlyph;
        Panel.Toggle("tray", _trayCaret, DockReplacementPanels.TraySize(glyph, _trayHidden.Count), () =>
        {
            var grid = new UniformGrid { Columns = DockReplacementPanels.TrayCols(_trayHidden.Count), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, AllowDrop = true, Background = Brushes.Transparent };
            for (int i = 0; i < _trayHidden.Count; i++)
            {
                var cell = TrayButton(_trayHidden[i], glyph + 16, inPanel: true);
                int slot = i;
                DropTo(cell, id => HideTray(id, slot));
                grid.Children.Add(cell);
            }
            DropTo(grid, id => HideTray(id, _trayHidden.Count));
            if (_trayHidden.Count > 0) return grid;
            var none = new TextBlock
            {
                Text = Loc.T("没有隐藏的图标。把图标拖到这里即可隐藏。", "No hidden icons. Drag one here to hide it."), Foreground = _ink, Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4),
            };
            var holder = new Grid { AllowDrop = true, Background = Brushes.Transparent, Children = { none } };
            DropTo(holder, id => HideTray(id, 0));
            return holder;
        }, focus: _trayCaret.IsKeyboardFocused, underlay: BarBehind());
    }

    // Kept on the bar at the tray's slot (before its icon there; the end past the last).
    private void KeepTray(string id, int slot) =>
        _tray!.Save(DockReplacementTray.Promote(_settings.TrayShown, id, DockReplacementTray.ShownSlot(_settings.TrayShown, _trayVisible, slot)), _settings.TrayHidden);

    // Into the panel at its cell.
    private void HideTray(string id, int slot)
    {
        var shown = DockReplacementTray.Demote(_settings.TrayShown, id);
        _tray!.Save(shown, DockReplacementTray.PlaceHidden(_settings.TrayHidden, shown, _trayHidden, id, slot));
    }

    private static void DropTo(FrameworkElement target, Action<string> drop)
    {
        target.AllowDrop = true;
        target.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(TrayFormat) ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
        target.Drop += (_, e) =>
        {
            if (e.Data.GetData(TrayFormat) is not string id) return;
            e.Handled = true;
            // After the drag's own loop ends: the save draws the bar again.
            target.Dispatcher.BeginInvoke(() => drop(id));
        };
    }

    // Two icons take no click from a tray that is not Windows' own: Windows Security's arrives with no callback message, and
    // FortiClient ignores the messages it is sent. A left click opens their window here instead.
    private static bool OpenDeaf(string? path)
    {
        var target = System.IO.Path.GetFileName(path)?.ToLowerInvariant() switch
        {
            "securityhealthsystray.exe" => "windowsdefender:",
            "fortitray.exe" => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, "FortiClient.exe"),
            _ => null,
        };
        if (target is null) return false;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); return true; }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.FileNotFoundException) { return false; }
    }

    private FrameworkElement TrayButton(DockTrayIcon info, int? width, bool inPanel)
    {
        var icon = _tray!.Icons.First(i => i.Info.Key == info.Key).Icon;
        int glyph = TrayGlyph;
        var image = new Image { Source = TrayPicture(icon), Width = glyph, Height = glyph };
        var element = Slot(string.IsNullOrWhiteSpace(info.Tip) ? Loc.T("通知区域", "Notification area") : info.Tip, image, width: width);
        var button = ButtonOf(element)!;
        // The slot is as tall as the bar; in the panel it is a square cell, so the icon sits in the middle of its hover fill.
        if (inPanel && button.Content is FrameworkElement cell)
        {
            cell.Height = glyph + 16;
            button.SetValue(StateInsetProperty, new Thickness(2));
        }
        button.Tag = TrayMark;
        button.ToolTip = string.IsNullOrWhiteSpace(info.Tip) ? null : info.Tip;
        // A picture or tip that changes on its own (Task Manager's graph, a VPN's traffic, every second) updates here, not by drawing the bar again.
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(NotifyIcon.Icon)) image.Source = TrayPicture(icon);
            else if (e.PropertyName == nameof(NotifyIcon.Title) && !string.IsNullOrWhiteSpace(icon.Title))
            {
                button.ToolTip = icon.Title;
                System.Windows.Automation.AutomationProperties.SetName(button, icon.Title);
            }
        }
        button.Loaded += (_, _) => { icon.PropertyChanged -= Changed; icon.PropertyChanged += Changed; };
        button.Unloaded += (_, _) => icon.PropertyChanged -= Changed;
        uint DoubleClick() => DockShared.GetDoubleClickTime();
        void Send(MouseButton which)
        {
            if (which == MouseButton.Left && OpenDeaf(icon.Path)) return;
            DockShared.Place(icon, button);
            icon.IconMouseDown(which, DockShared.CursorParam(), (int)DoubleClick());
            icon.IconMouseUp(which, DockShared.CursorParam(), (int)DoubleClick());
        }
        button.PreviewMouseDown += (_, e) => { _trayPressAt = e.GetPosition(this); _trayDragged = false; e.Handled = true; button.CaptureMouse(); };
        button.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _trayDragged || !button.IsMouseCaptured) return;
            var at = e.GetPosition(this);
            if (Math.Abs(at.X - _trayPressAt.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(at.Y - _trayPressAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _trayDragged = true;
            button.ReleaseMouseCapture();
            element.Opacity = 0.4;
            DragDrop.DoDragDrop(button, new DataObject(TrayFormat, info.Id), DragDropEffects.Move);
            element.Opacity = 1;
        };
        button.PreviewMouseUp += (_, e) =>
        {
            e.Handled = true;
            button.ReleaseMouseCapture();
            if (!_trayDragged) Send(e.ChangedButton);
        };
        // Enter or Space on the focused icon: a left click.
        button.Click += (_, _) => Send(MouseButton.Left);
        var rest = new DispatcherTimer { Interval = TrayRest };
        bool told = false;
        rest.Tick += (_, _) => { rest.Stop(); DockShared.Place(icon, button); icon.IconMouseEnter(DockShared.CursorParam()); told = true; };
        button.MouseEnter += (_, _) => rest.Start();
        button.MouseMove += (_, _) => { if (told) icon.IconMouseMove(DockShared.CursorParam()); };
        button.MouseLeave += (_, _) => { rest.Stop(); if (told) icon.IconMouseLeave(DockShared.CursorParam()); told = false; };
        return element;
    }

    private ImageSource? TrayPicture(NotifyIcon icon)
    {
        var source = icon.Icon;
        // ManagedShell supplies this placeholder when it cannot read the app's tray bitmap.
        if (source is BitmapImage { UriSource.OriginalString: "pack://application:,,,/ManagedShell.Common;component/Resources/nullIcon.png" }
            && !string.IsNullOrEmpty(icon.Path))
            source = DockAppWindows.Icon(icon.Path, 32) ?? source;
        return Inked(source);
    }

    // A plain white glyph, drawn for Windows' dark taskbar, takes the bar's ink on a light bar so it stays readable (Crest #93).
    private ImageSource? Inked(ImageSource? source)
    {
        if (source is not BitmapSource bitmap || _ink is not SolidColorBrush { Color: var ink } || ink.R + ink.G + ink.B > 3 * 128) return source;
        try
        {
            var bgra = bitmap.Format == PixelFormats.Pbgra32 ? bitmap : new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
            int stride = bgra.PixelWidth * 4;
            var pixels = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(pixels, stride, 0);
            if (!TrayIconTint.IsLightGlyph(pixels)) return source;
            var inked = BitmapSource.Create(bgra.PixelWidth, bgra.PixelHeight, bgra.DpiX, bgra.DpiY, PixelFormats.Pbgra32, null, TrayIconTint.Recolor(pixels, ink.R, ink.G, ink.B), stride);
            inked.Freeze();
            return inked;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException) { return source; }
    }

    // A press on a tray icon is the icon's, not the start of dragging the whole tray along the bar.
    private static bool OnTrayIcon(object? source)
    {
        for (var at = source as DependencyObject; at is not null; at = VisualTreeHelper.GetParent(at) ?? LogicalTreeHelper.GetParent(at))
            if (at is Button { Tag: var tag } && ReferenceEquals(tag, TrayMark)) return true;
        return false;
    }
}
