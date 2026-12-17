using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// The bar by keyboard (Step 17), after Crest's: Win+T goes round the app buttons, Win+B to the notification area, the arrows step
// along every button of the bar (no wrap), Enter or Space clicks the focused one, Esc gives the keyboard back.
internal sealed partial class DockReplacementBar
{
    /// <summary>The app buttons in the bar's order as laid (per window while the fit says so), those behind "…" too.</summary>
    public IReadOnlyList<DockBarApp> Laid { get; private set; } = [];

    /// <summary>Esc on a focused button: the keyboard goes back to the app it came from.</summary>
    public event Action? KeysDone;

    private bool _keysWired;

    private void WireKeys()
    {
        if (_keysWired) return;
        _keysWired = true;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !_dragging && !_appDragging) { KeysDone?.Invoke(); e.Handled = true; return; }
            var buttons = Buttons();
            int at = buttons.FindIndex(b => b.IsKeyboardFocusWithin);
            // Shift+F10 or the Menu key opens the focused item's menu, as Crest's: the same path as a right click on it.
            if (at >= 0 && (e.Key == Key.Apps || (e.Key == Key.System && e.SystemKey == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)))
            {
                buttons[at].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right) { RoutedEvent = MouseRightButtonUpEvent });
                e.Handled = true;
                return;
            }
            if (DockReplacementMotion.BarArrow(e.Key.ToString(), at, buttons.Count) is { } to) { buttons[to].Focus(); e.Handled = true; }
        };
    }

    // Every button on the bar, left to right.
    private List<Button> Buttons()
    {
        var found = new List<Button>();
        void Walk(DependencyObject at)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            {
                var child = VisualTreeHelper.GetChild(at, i);
                if (child is Button { IsVisible: true } b) { found.Add(b); continue; }
                Walk(child);
            }
        }
        Walk(this);
        return found.OrderBy(b => b.TranslatePoint(new Point(0, 0), this).X).ToList();
    }

    private List<Button> AppButtons() => (_appsRow?.Children.OfType<FrameworkElement>() ?? []).Select(ButtonOf).OfType<Button>().ToList();

    /// <summary>Win+T: the next app button (by 1) or the one before (by -1), round.</summary>
    public void FocusApp(int by)
    {
        WireKeys();
        var buttons = AppButtons();
        if (buttons.Count == 0) return;
        int at = buttons.FindIndex(b => b.IsKeyboardFocusWithin);
        buttons[DockReplacementMotion.CycleKey(at, buttons.Count, by)].Focus();
    }

    /// <summary>Win+B: the notification area's button, else the bar's last button.</summary>
    public void FocusTray()
    {
        WireKeys();
        var tray = _placed.FirstOrDefault(p => p.Id == "tray").Element;
        (tray is null ? Buttons().LastOrDefault() : ButtonOf(tray))?.Focus();
    }

    /// <summary>The drawn button of an app or folder, or null when it waits behind "…".</summary>
    public Button? AppButton(string key) => AppButtons().FirstOrDefault(b => (b.Tag as DockApp)?.Key == key);
}
