using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeckIsland.Core;

namespace DeckIsland;

/// <summary>An app as the live bar draws it: the app, its icon and whether one of its windows is asking for attention.</summary>
internal sealed record DockBarApp(DockApp App, ImageSource? Icon, bool Flashing, string? Title = null, IReadOnlyList<DockBarApp>? FolderApps = null)
{
    public bool IsFolder => FolderApps is not null;
}

// The live bar's app buttons (Step 13), after Crest's TaskbarWindow: the icon with the open marker under it, a flash while a window
// asks for attention; a click opens, brings forward or minimizes (DockReplacementWindow), the middle button acts as the setting
// says, the right one opens the app's menu, and dragging one along the apps moves it there among the pinned apps.
internal sealed partial class DockReplacementBar
{
    private static readonly Brush Attention = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0x9F, 0x0A));
    private readonly IReadOnlyList<DockBarApp>? _realApps;
    private readonly IReadOnlyList<DockBarApp>? _perWindow;
    private StackPanel? _appsRow;
    private (DockApp App, Point At, FrameworkElement Element)? _appPress;
    private bool _appDragging;

    public event Action<DockApp>? AppClicked;
    // The pointer rests on an app button, or left it (null).
    public event Action<DockApp?, FrameworkElement?>? AppHovered;
    public event Action<DockApp>? AppMiddleClicked;
    public event Action<DockApp, FrameworkElement>? AppMenu;
    // Dragged before another app (null: to the end).
    public event Action<DockApp, DockApp?>? AppMoved;

    private FrameworkElement RealApp(DockBarApp shown, double size, int? width, double? label = null)
    {
        var app = shown.App;
        var face = new Grid { Width = size, Height = size };
        if (shown.Flashing)
        {
            var glow = new Border { Background = Attention, CornerRadius = new CornerRadius(size / 4), Margin = new Thickness(-size / 6) };
            glow.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            face.Children.Add(glow);
        }
        face.Children.Add(shown.FolderApps is { } inside ? FolderFace(inside, size)
            : shown.Icon is { } icon ? new Image { Source = icon, Width = size, Height = size }
            : Glyph("\uE737", size * 0.8));
        if (_settings.WindowCount && DockReplacementApps.Badge(app.Windows.Count) is { } count) face.Children.Add(Badge(count, size));
        FrameworkElement content = face;
        int? slotWidth = width;
        if (label is { } w && shown.Title is { } title)
        {
            // A window's own button: its icon and title, as wide as the fit gives.
            var text = Text(title, 12);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.TextAlignment = TextAlignment.Left;
            text.Margin = new Thickness(8, 0, 0, 0);
            var row = new DockPanel { Width = w - 16, LastChildFill = true };
            row.Children.Add(face);
            row.Children.Add(text);
            content = row;
            slotWidth = (int)w;
        }
        string name = shown.Title ?? app.Name;
        if (_settings.WindowCount && app.Windows.Count > 1) name = Loc.T($"{name}，{app.Windows.Count} 个窗口", $"{name}, {app.Windows.Count} windows");
        var element = Slot(name, content, width: slotWidth, open: app.Open, active: app.Active);
        if (shown.FolderApps is { } apps)
        {
            // A folder: its apps in a panel over the bar; its own menu on the right button; it moves along the bar as one.
            element = WithPanel(element, DockReplacementFolders.Key(app.Key), () => apps.Select(a => RealApp(a, _icon, null)), PanelLayout.Grid, title: app.Name);
            var folderButton = element as Button ?? ((Panel)element).Children.OfType<Button>().Single();
            folderButton.Tag = app;
            folderButton.MouseRightButtonUp += (_, e) => { AppMenu?.Invoke(app, element); e.Handled = true; };
            if (_edit is not null) WatchAppDrag(folderButton, app, element);
            return element;
        }
        var button = element as Button ?? ((Panel)element).Children.OfType<Button>().Single();
        button.Tag = app;
        AutomationProperties.SetItemStatus(button, app.Open ? Loc.T("已打开", "Open") : "");
        button.Click += (_, _) => { if (!_appDragging) { CloseFolderPanels(button); AppHovered?.Invoke(null, null); AppClicked?.Invoke(app); } };
        button.MouseEnter += (_, _) => { if (!_appDragging) AppHovered?.Invoke(app, element); };
        button.MouseLeave += (_, _) => AppHovered?.Invoke(null, null);
        button.PreviewMouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { AppMiddleClicked?.Invoke(app); e.Handled = true; } };
        button.MouseRightButtonUp += (_, e) => { AppMenu?.Invoke(app, element); e.Handled = true; };
        if (_edit is not null && width is not null) WatchAppDrag(button, app, element);
        return element;
    }

    // Crest's search box: a 120 px pill with the sparkles and "Search or open", sized with the widgets; a click opens the search.
    private FrameworkElement SearchBox()
    {
        var hint = Text(Loc.T("搜索或打开", "Search or open"), 12 * _widgetFactor, new SolidColorBrush(Color.FromArgb(0x99, 0xF2, 0xF2, 0xF4)));
        hint.TextWrapping = TextWrapping.NoWrap;
        hint.FontWeight = FontWeights.Normal;
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        hint.TextAlignment = TextAlignment.Left;
        var row = new DockPanel { Width = 120 * _widgetFactor - 20, LastChildFill = true };
        var sparkle = Glyph("\uE945", 14 * _widgetFactor, new SolidColorBrush(Color.FromRgb(0x8E, 0x9C, 0xFF)));
        sparkle.Margin = new Thickness(0, 0, 6, 0);
        row.Children.Add(sparkle);
        row.Children.Add(hint);
        return Pill(Loc.T("搜索或打开", "Search or open"), row);
    }

    private void WatchAppDrag(Button button, DockApp app, FrameworkElement element)
    {
        button.PreviewMouseLeftButtonDown += (_, e) => _appPress = (app, e.GetPosition(_desktop), element);
        button.PreviewMouseMove += (_, e) => DragApp(e);
        button.PreviewMouseLeftButtonUp += (_, e) => { if (DropApp(e.GetPosition(_desktop))) e.Handled = true; };
        button.LostMouseCapture += (_, _) => { if (_appDragging && Mouse.Captured is null) EndAppDrag(); };
    }

    // A click on an app in a folder's panel closes the panel.
    private static void CloseFolderPanels(DependencyObject from)
    {
        for (var at = from; at is not null; at = LogicalTreeHelper.GetParent(at) ?? VisualTreeHelper.GetParent(at))
            if (at is Popup popup) { popup.IsOpen = false; return; }
    }

    // A folder's face: its first four apps' icons, two by two, on a soft tile (Crest's folderGrid).
    private FrameworkElement FolderFace(IReadOnlyList<DockBarApp> apps, double size)
    {
        var (mini, pad) = DockReplacementFolders.Grid((int)size);
        var grid = new UniformGrid { Rows = 2, Columns = 2, Width = 2 * mini + pad, Height = 2 * mini + pad };
        foreach (var a in apps.Take(4))
            grid.Children.Add(new Border
            {
                Width = mini, Height = mini, Margin = new Thickness(0, 0, pad / 2.0, pad / 2.0),
                Child = a.Icon is { } icon ? new Image { Source = icon } : Glyph("\uE737", mini * 0.8),
            });
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), Padding = new Thickness(pad),
            Background = _highContrast ? SystemColors.WindowBrush : new SolidColorBrush(Color.FromArgb(0x33, 0xA0, 0xA0, 0xA0)),
            Child = grid,
        };
    }

    // The window count at the icon's top end corner, in the button's name for screen readers.
    private FrameworkElement Badge(string count, double size) => new Border
    {
        MinWidth = 14, Height = 14, CornerRadius = new CornerRadius(7), Padding = new Thickness(4, 0, 4, 0),
        Background = _ink, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, -4, -6, 0), IsHitTestVisible = false,
        Child = new TextBlock
        {
            Text = count, FontSize = 10, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
            Foreground = _highContrast ? SystemColors.WindowBrush : new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)),
        },
    };

    private void DragApp(MouseEventArgs e)
    {
        if (_appPress is not { } press || e.LeftButton != MouseButtonState.Pressed) return;
        var at = e.GetPosition(_desktop);
        if (!_appDragging)
        {
            if (Math.Abs(at.X - press.At.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            _appDragging = true;
            AppHovered?.Invoke(null, null);
            press.Element.Opacity = 0.4;
            press.Element.CaptureMouse();
            _overlay = new Canvas { IsHitTestVisible = false };
            _line = new Border { Width = 2, Height = _icon, CornerRadius = new CornerRadius(1), Background = Accent };
            _overlay.Children.Add(_line);
            _desktop.Children.Add(_overlay);
        }
        RestOver(at);
        var (_, lineX) = AppDropAt(at);
        var bar = Bounds(this);
        Canvas.SetLeft(_line!, lineX - 1);
        Canvas.SetTop(_line!, bar.Top + (bar.Height - _icon) / 2);
    }

    // The app button whose middle is right of the pointer goes after the dragged one; past them all, the end.
    private (DockApp? Before, double LineX) AppDropAt(Point at)
    {
        var buttons = (_appsRow?.Children.OfType<FrameworkElement>() ?? [])
            .Select(e => (Element: e, App: (e as Button ?? (e as Panel)?.Children.OfType<Button>().FirstOrDefault())?.Tag as DockApp))
            .Where(x => x.App is not null && x.App.Key != _appPress?.App.Key)
            .Select(x => (x.App, Box: Bounds(x.Element)))
            .ToList();
        var before = buttons.FirstOrDefault(x => x.Box.Left + x.Box.Width / 2 > at.X);
        double gap = DockReplacementLayout.ItemGap / 2.0;
        double line = before.App is not null ? before.Box.Left - gap : buttons.Count > 0 ? buttons[^1].Box.Right + gap : at.X;
        return (before.App, line);
    }

    private bool DropApp(Point at)
    {
        if (!_appDragging || _appPress is not { } press) { _appPress = null; return false; }
        var (before, _) = AppDropAt(at);
        var into = FolderTarget();
        EndAppDrag();
        // After the release, as for items: the edit draws the bar again.
        if (into is not null) Dispatcher.BeginInvoke(() => AppFolded?.Invoke(press.App, into));
        else Dispatcher.BeginInvoke(() => AppMoved?.Invoke(press.App, before));
        return true;
    }

    private void EndAppDrag()
    {
        if (_appPress is { } press) { press.Element.Opacity = 1; press.Element.ReleaseMouseCapture(); }
        if (_overlay is not null) _desktop.Children.Remove(_overlay);
        _overlay = null; _line = null;
        _appPress = null;
        EndRest();
        // The click that ends a drag is not a click on the app.
        Dispatcher.BeginInvoke(() => _appDragging = false);
    }
}
