// Ported from BrimDeck (MoFeng2223/BrimDeck), renamed for DeckIsland.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Modules;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    private string _miniAppsNavigationKey = "";
    private bool _miniAppsReordering;
    private IReadOnlyList<Contribution<ModuleWidget>> ModuleWidgetEntries(string? owner = null) => _app.Modules.Registry.List<ModuleWidget>()
        .Where(w => owner is null || w.ModuleId == owner)
        .OrderBy(w => w.ModuleId, StringComparer.Ordinal).ThenBy(WidgetOrder).ThenBy(w => w.Id, StringComparer.Ordinal).ToArray();
    private bool WidgetEnabled(Contribution<ModuleWidget> widget) => _app.Modules.Invoke(widget.ModuleId, "widget state", widget.Value.Enabled);
    private int WidgetOrder(Contribution<ModuleWidget> widget) => widget.Value.ReadOrder is { } read
        ? _app.Modules.Invoke(widget.ModuleId, "widget order", read) : widget.Value.Order;
    private string MiniAppsNavigationKey => $"{S.Modules.Enabled}/" + string.Join('|', ModuleWidgetEntries().Select(w => w.Id + ":" + WidgetEnabled(w) + ":" + WidgetOrder(w)));
    private IEnumerable<int> VisibleSettingsPages()
    {
        var dock = _app.DockReplacement.Settings;
        foreach (int page in PageOrder)
        {
            // Only while the other screens' bars have items of their own.
            if (page == DockOtherItemsPage && !(dock.Displays == DockDisplays.All && dock.OtherWidgets == DockOtherWidgets.Different)) continue;
            yield return page;
            if (page == ModulesPage)
                foreach (int extra in ExternalSettingsPages()) yield return extra;
            if (page != MiniAppsPage) continue;
            foreach (var entry in ModuleSettingsEntries().Where(e => e.Placement == ModuleSettingsPlacement.MiniApps && e.Visible)) yield return SettingsPageFor(entry.Contribution);
        }
    }
    private void RenderModuleWidgets(IReadOnlyList<Contribution<ModuleWidget>> widgets)
    {
        var rows = new StackPanel { Tag = NoDivider, Margin = new Thickness(0, 0, 0, TileGap - ListGap) };
        foreach (var widget in widgets) rows.Children.Add(ModuleWidgetManagementRow(widget, rows));
        RefreshWidgetArrows(rows);
        Group(rows);
    }

    // The first row cannot go up nor the last one down.
    private static void RefreshWidgetArrows(Panel rows)
    {
        for (int i = 0; i < rows.Children.Count; i++)
        {
            var arrows = ((Grid)((Border)rows.Children[i]).Child).Children.OfType<StackPanel>().Last().Children.OfType<Button>().Where(button => button.Tag is WidgetArrow).ToList();
            foreach (var arrow in arrows) arrow.IsEnabled = arrow.Tag is WidgetArrow.Up ? i > 0 : i < rows.Children.Count - 1;
        }
    }
    private enum WidgetArrow { Up, Down }

    private void MiniAppsSettingsPage()
    {
        var widgets = ModuleWidgetEntries();
        if (widgets.Count == 0)
        {
            Group(TextLine(Loc.T("在模组页面启用计时器。", "Enable Timers in Modules to use Mini apps."), 12, TextSecondary));
            return;
        }
        foreach (var module in widgets.GroupBy(w => w.ModuleId))
        {
            RenderModuleWidgets(module.ToArray());
        }
    }

    private void RefreshMiniAppsNavigation()
    {
        if (_scroll is null || _miniAppsNavigationKey == MiniAppsNavigationKey) return;
        if (_miniAppsReordering) { BuildSettingsNavigation(_page); RevealMiniAppsNavigation(_page); }
        else ShowPage(_page);
    }
    private void RevealMiniAppsNavigation(int page)
    {
        var widgetPages = ModuleSettingsEntries().Where(e => e.Placement == ModuleSettingsPlacement.MiniApps).Select(e => e.Contribution.Id).ToHashSet(StringComparer.Ordinal);
        if (page != MiniAppsPage && !widgetPages.Contains(ModuleSettingsId(page))) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (_page != page || _navigation.Parent is not ScrollViewer scroll || !scroll.IsLoaded) return;
            scroll.UpdateLayout();
            var ids = _moduleSettingsPages.Where(p => widgetPages.Contains(p.Key)).Select(p => "settings-page-" + p.Value).ToHashSet();
            ids.Add("settings-page-" + MiniAppsPage);
            var entries = _navigation.Children.OfType<Button>().Where(button => ids.Contains(AutomationProperties.GetAutomationId(button))).ToArray();
            if (entries.Length == 0) return;
            double top = Math.Max(0, entries[0].TransformToAncestor(_navigation).Transform(new Point()).Y - 34);
            double bottom = entries[^1].TransformToAncestor(_navigation).Transform(new Point(0, entries[^1].ActualHeight)).Y + 8;
            if (bottom - top <= scroll.ViewportHeight) scroll.ScrollToVerticalOffset(Math.Clamp(scroll.VerticalOffset, Math.Max(0, bottom - scroll.ViewportHeight), top));
        });
    }
    private Border ExperimentalBadge()
    {
        var badge = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(7, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Background = UI.Brush(Inset), Child = TextLine(Loc.T("测试中", "Beta"), 9.5, TextSecondary, FontWeights.Medium) };
        AutomationProperties.SetName(badge, Loc.T("测试中", "Beta")); return badge;
    }
    private Border ModuleWidgetManagementRow(Contribution<ModuleWidget> entry, StackPanel rows)
    {
        string title = Loc.T(entry.Value.Name, entry.Value.NameEn);
        var row = new Grid { Background = Brushes.Transparent };
        row.ColumnDefinitions.Add(new() { Width = new GridLength(PartHandleWidth) }); row.ColumnDefinitions.Add(new() { Width = new GridLength(46) }); row.ColumnDefinitions.Add(new()); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var handle = new Border { Width = 22, Background = Brushes.Transparent, Cursor = entry.Value.MoveTo is null ? Cursors.Arrow : Cursors.SizeAll,
            HorizontalAlignment = HorizontalAlignment.Left, Child = Grip(TextTertiary), Opacity = entry.Value.MoveTo is null ? .3 : 1 };
        row.Children.Add(handle);
        var mark = Mark(Initials(title, 1)); mark.HorizontalAlignment = HorizontalAlignment.Left; Grid.SetColumn(mark, 1); row.Children.Add(mark);
        var label = SettingLabel(title); Grid.SetColumn(label, 2); row.Children.Add(label);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Border? tile = null;
        if (entry.Value.MoveTo is not null)
        {
            Button Arrow(WidgetArrow direction)
            {
                var arrow = ArrowButton(direction == WidgetArrow.Up, title, () =>
                {
                    int target = rows.Children.IndexOf(tile!) + (direction == WidgetArrow.Up ? -1 : 1);
                    if (target < 0 || target >= rows.Children.Count) return;
                    rows.Children.Remove(tile!); rows.Children.Insert(target, tile!); SaveOrder(rows);
                });
                arrow.Tag = direction;
                return arrow;
            }
            actions.Children.Add(Arrow(WidgetArrow.Up)); actions.Children.Add(Arrow(WidgetArrow.Down));
        }
        if (ModuleSettingEntry(entry.Value.SettingsId) is { } settingsEntry && settingsEntry.ModuleId == entry.ModuleId)
        {
            var settings = Outline(ActionButton(Loc.T("设置", "Settings"), () => ShowModuleSettings(entry.Value.SettingsId)));
            settings.Visibility = WidgetEnabled(entry) ? Visibility.Visible : Visibility.Hidden; settings.Margin = new Thickness(16, 0, 16, 0);
            AutomationProperties.SetName(settings, title + Loc.T("设置", " settings")); actions.Children.Add(settings);
        }
        var toggle = ModuleToggle(title, WidgetEnabled(entry), enabled =>
        {
            if (!ModuleWidgetEntries(entry.ModuleId).Any(w => ReferenceEquals(w, entry))) return;
            _app.Modules.Invoke(entry.ModuleId, "toggle widget", () => { entry.Value.SetEnabled(enabled); return true; });
            RefreshMiniAppsNavigation();
        });
        AutomationProperties.SetAutomationId(toggle, "widget-enable-" + entry.Id); actions.Children.Add(toggle);
        Grid.SetColumn(actions, 3); row.Children.Add(actions);
        void SaveOrder(Panel list)
        {
            RefreshWidgetArrows(list);
            var order = list.Children.OfType<Border>().Select(item => item.Tag as string).Where(id => id is not null).ToArray();
            var current = ModuleWidgetEntries(entry.ModuleId);
            if (!current.Any(w => ReferenceEquals(w, entry)) || order.Length != current.Count
                || order.Any(id => !current.Any(w => w.Id == id))) return;
            _miniAppsReordering = true;
            try
            {
                for (int index = 0; index < order.Length; index++)
                    if (current.FirstOrDefault(w => w.Id == order[index]) is { } widget && widget.Value.MoveTo is { } move)
                    { int target = index; _app.Modules.Invoke(widget.ModuleId, "reorder widget", () => { move(target); return true; }); }
                BuildSettingsNavigation(_page);
                _moduleStructure = ModuleStructure(); // Keep the drag's existing row animation alive during the queued host refresh.
            }
            finally { _miniAppsReordering = false; }
        }
        if (entry.Value.MoveTo is not null) AttachDrag(handle, title, () => rows, WidgetRowHeight + ListGap, SaveOrder);
        AutomationProperties.SetHelpText(handle, Loc.T("拖动调整", "Drag to reorder ") + title);
        return tile = ListTile(row, WidgetRowHeight, entry.Id);
    }
    private const double WidgetRowHeight = 58;
}
