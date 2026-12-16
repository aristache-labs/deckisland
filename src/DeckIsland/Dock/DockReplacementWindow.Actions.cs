using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// What the live bar's Start, DeckIsland button and empty space do (Step 12), after Crest's TaskbarWindow and BarMenu: Start opens
// Windows' Start and, right-clicked, its Win+X menu; the DeckIsland button and a right click beside the buttons open DeckIsland's
// menu; a double click beside them shows the desktop or opens Task Manager when the setting says so. Windows' surfaces need a moment
// to come to the front, so each of these holds the bar up briefly (DockAutoHide.BriefHold).
internal sealed partial class DockReplacementWindow
{
    private DateTime _heldUntil;
    private ContextMenu? _menu;

    private void HoldBriefly() => _heldUntil = DateTime.UtcNow + DockAutoHide.BriefHold;
    private bool BrieflyHeld => DateTime.UtcNow < _heldUntil;

    private void WireActions(DockReplacementBar bar)
    {
        bar.ItemClicked += (id, element) =>
        {
            if (id == "start") { HoldBriefly(); DockShell.OpenStart(); }
            else if (id == "deckisland") OpenMenu(element);
            else if (id == "tray") bar.ToggleTray();
            else if (id == "status") bar.ToggleQuick();
            else if (id == "clock") bar.ToggleClock();
            else if (id == "weather") bar.ToggleWeather();
            else if (id == DockReplacementItems.WindowsPrefix + "search") { HoldBriefly(); DockShell.OpenSearch(); }
            else if (id == DockReplacementItems.WindowsPrefix + "searchbox") ToggleSearch(element);
        };
        bar.ItemMenu += (id, element) =>
        {
            if (id == "start") { HoldBriefly(); DockShell.OpenPowerMenu(); }
            else OpenMenu(null);
        };
        bar.EmptyMenu += () => OpenMenu(null);
        bar.EmptyDoubleClick += () =>
        {
            switch (Settings.EmptySpaceDoubleClick)
            {
                case DockEmptySpaceAction.ShowDesktop: HoldBriefly(); DockShell.ToggleDesktop(); break;
                case DockEmptySpaceAction.TaskManager: HoldBriefly(); DockAppWindows.Launch("taskmgr.exe"); break;
            }
        };
    }

    // DeckIsland's menu, over the button it came from or the pointer: the island, Task Manager, the Dock's settings and items,
    // Start with Windows and Auto-hide (ticked as they are now) and Quit.
    private void OpenMenu(FrameworkElement? anchor)
    {
        _menu ??= DockMenus.Create();
        var menu = _menu;
        menu.Items.Clear();
        void Add(string header, Action action, bool? check = null)
        {
            var item = new MenuItem { Header = header };
            if (check is { } on) { item.IsCheckable = true; item.IsChecked = on; }
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(Loc.T("打开 DeckIsland", "Open DeckIsland"), () => _app.Deck.OpenFromHotkey(byKey: false));
        Add(Loc.T("任务管理器", "Task Manager"), () => DockAppWindows.Launch("taskmgr.exe"));
        Add(Loc.T("设置…", "Settings…"), () => _app.OpenSettingsPage(SettingsWindow.DockSettingsPage));
        Add(Loc.T("添加小组件…", "Add widget…"), () => _app.OpenSettingsPage(SettingsWindow.DockItemsPage));
        Add(Loc.T("开机自启动", "Start with Windows"), ToggleStartup, StartupRegistration.IsEnabled());
        Add(Loc.T("自动隐藏", "Auto-hide"), () => _app.DockReplacement.Edit(s => s.AutoHide = !s.AutoHide), Settings.AutoHide);
        menu.Items.Add(new Separator());
        Add(Loc.T("退出 DeckIsland", "Quit DeckIsland"), _app.ExitApplication);
        menu.PlacementTarget = anchor ?? this;
        menu.Placement = anchor is null ? PlacementMode.MousePoint : Settings.Edge == DockEdge.Top ? PlacementMode.Bottom : PlacementMode.Top;
        // The bar never takes focus; the menu needs it, or a click elsewhere would not close it.
        DockAppWindows.Focus(_handle);
        menu.IsOpen = true;
    }

    // A menu drawn as the legacy Dock's (DockMenu.xaml), dark as the bar's ink is light.
    private static class DockMenus
    {
        private static ResourceDictionary? _styles;
        public static ContextMenu Create()
        {
            _styles ??= new ResourceDictionary { Source = new Uri("/DeckIsland;component/Dock/DockMenu.xaml", UriKind.Relative) };
            var menu = new ContextMenu { Style = (Style)_styles["DockMenu"] };
            menu.Resources[typeof(MenuItem)] = _styles["DockMenuItem"];
            menu.Resources[MenuItem.SeparatorStyleKey] = _styles["DockMenuSeparator"];
            menu.Resources["DockMenuBack"] = UI.Brush("#F51E1E21");
            menu.Resources["DockMenuRim"] = UI.Brush("#1FFFFFFF");
            menu.Resources["DockMenuHover"] = UI.Brush("#1AFFFFFF");
            menu.Resources["DockMenuText"] = UI.Brush("#F2F2F4");
            menu.Resources["DockMenuDim"] = UI.Brush("#99F2F2F4");
            menu.Resources["DockMenuAccent"] = UI.Brush("#0A84FF");
            return menu;
        }
    }

    // As Settings → General's switch does; Windows may refuse, and the tick shows the real state the next time.
    private void ToggleStartup()
    {
        bool on = !StartupRegistration.IsEnabled();
        try { StartupRegistration.SetEnabled(on); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return; }
        var copy = _app.Settings.Copy(); copy.LaunchAtStartup = on; _app.UpdateSettings(copy);
    }

    private DockReplacementSearchPanel? _search;
    private DateTime _searchClosed;

    // The search panel over the search box; a second click closes it (the click that took the focus from it already did).
    private void ToggleSearch(FrameworkElement box)
    {
        if (_search is not null || DateTime.UtcNow - _searchClosed < TimeSpan.FromMilliseconds(300)) { _search?.Close(); return; }
        var topLeft = box.PointToScreen(new Point(0, 0));
        var bottomRight = box.PointToScreen(new Point(box.ActualWidth, box.ActualHeight));
        _search = new DockReplacementSearchPanel(_app, new Rect(topLeft, bottomRight), Settings.Edge == DockEdge.Top, Settings.SearchGlow);
        _search.Closed += (_, _) => { _search = null; _searchClosed = DateTime.UtcNow; };
        _search.Show();
    }
}
