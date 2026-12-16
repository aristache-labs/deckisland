using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeckIsland.Core;

namespace DeckIsland;

/// <summary>An app as the live bar draws it: the app, its icon and whether one of its windows is asking for attention.</summary>
internal sealed record DockBarApp(DockApp App, ImageSource? Icon, bool Flashing);

// The live bar's app buttons (Step 13), after Crest's TaskbarWindow: the icon with the open marker under it, a flash while a window
// asks for attention; a click opens, brings forward or minimizes (DockReplacementWindow), the middle button acts as the setting
// says, the right one opens the app's menu, and dragging one along the apps moves it there among the pinned apps.
internal sealed partial class DockReplacementBar
{
    private static readonly Brush Attention = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0x9F, 0x0A));
    private readonly IReadOnlyList<DockBarApp>? _realApps;
    private StackPanel? _appsRow;
    private (DockApp App, Point At, FrameworkElement Element)? _appPress;
    private bool _appDragging;

    public event Action<DockApp>? AppClicked;
    public event Action<DockApp>? AppMiddleClicked;
    public event Action<DockApp, FrameworkElement>? AppMenu;
    // Dragged before another app (null: to the end).
    public event Action<DockApp, DockApp?>? AppMoved;

    private FrameworkElement RealApp(DockBarApp shown, double size, int? width)
    {
        var app = shown.App;
        var face = new Grid { Width = size, Height = size };
        if (shown.Flashing)
        {
            var glow = new Border { Background = Attention, CornerRadius = new CornerRadius(size / 4), Margin = new Thickness(-size / 6) };
            glow.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            face.Children.Add(glow);
        }
        face.Children.Add(shown.Icon is { } icon
            ? new Image { Source = icon, Width = size, Height = size }
            : Glyph("", size * 0.8));
        var element = Slot(app.Name, face, width: width, open: app.Open, active: app.Active);
        var button = element as Button ?? ((Panel)element).Children.OfType<Button>().Single();
        button.Tag = app;
        AutomationProperties.SetItemStatus(button, app.Open ? Loc.T("已打开", "Open") : "");
        button.Click += (_, _) => { if (!_appDragging) AppClicked?.Invoke(app); };
        button.PreviewMouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { AppMiddleClicked?.Invoke(app); e.Handled = true; } };
        button.MouseRightButtonUp += (_, e) => { AppMenu?.Invoke(app, element); e.Handled = true; };
        if (_edit is null) return element;
        button.PreviewMouseLeftButtonDown += (_, e) => _appPress = (app, e.GetPosition(_desktop), element);
        button.PreviewMouseMove += (_, e) => DragApp(e);
        button.PreviewMouseLeftButtonUp += (_, e) => { if (DropApp(e.GetPosition(_desktop))) e.Handled = true; };
        button.LostMouseCapture += (_, _) => { if (_appDragging && Mouse.Captured is null) EndAppDrag(); };
        return element;
    }

    private void DragApp(MouseEventArgs e)
    {
        if (_appPress is not { } press || e.LeftButton != MouseButtonState.Pressed) return;
        var at = e.GetPosition(_desktop);
        if (!_appDragging)
        {
            if (Math.Abs(at.X - press.At.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            _appDragging = true;
            press.Element.Opacity = 0.4;
            press.Element.CaptureMouse();
            _overlay = new Canvas { IsHitTestVisible = false };
            _line = new Border { Width = 2, Height = _icon, CornerRadius = new CornerRadius(1), Background = Accent };
            _overlay.Children.Add(_line);
            _desktop.Children.Add(_overlay);
        }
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
        EndAppDrag();
        // After the release, as for items: the edit draws the bar again.
        Dispatcher.BeginInvoke(() => AppMoved?.Invoke(press.App, before));
        return true;
    }

    private void EndAppDrag()
    {
        if (_appPress is { } press) { press.Element.Opacity = 1; press.Element.ReleaseMouseCapture(); }
        if (_overlay is not null) _desktop.Children.Remove(_overlay);
        _overlay = null; _line = null;
        _appPress = null;
        // The click that ends a drag is not a click on the app.
        Dispatcher.BeginInvoke(() => _appDragging = false);
    }
}
