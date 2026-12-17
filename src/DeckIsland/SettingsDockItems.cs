using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// Settings → Dock → Items, after Crest's TaskbarItems and WidgetRows: each zone's items in order, a row per item with its grip, icon,
// Remove, Move up, Move down and zone menu; each zone's Add widget, Add tool and Add Windows button. Rows drag within and across zones.
public sealed partial class SettingsWindow
{
    private const string DockItemFormat = "DeckIsland.DockItem";
    private static readonly FontFamily DockSymbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private Point? _dockDragFrom;

    private static string DockZoneName(DockZone zone) => zone switch
    {
        DockZone.Left => Loc.T("左侧", "Left"),
        DockZone.Center => Loc.T("居中", "Center"),
        _ => Loc.T("右侧", "Right"),
    };

    private void DockItems(DockReplacementSettings d)
    {
        var rows = new List<FrameworkElement>();
        foreach (var zone in Enum.GetValues<DockZone>())
        {
            var ids = DockReplacementItems.Of(d.Zones, zone);
            rows.Add(DockZoneHeader(d.Zones, zone, ids.Count));
            for (int i = 0; i < ids.Count; i++) rows.Add(DockItemRow(zone, ids[i], i == 0, i == ids.Count - 1));
        }
        if (d.Shape == DockBarShape.Capsule)
            rows.Add(DockNote(Loc.T("胶囊", "Capsule"), Loc.T("胶囊形状会把三个区域在中间排成一行：左、中、右。这里的区域保持不变。",
                "As a capsule, the taskbar lines the three areas up in the middle: left, center, right. The areas here stay as they are.")));
        DockCard(rows);
        DockImportCard(d);
    }

    private FrameworkElement DockZoneHeader(DockZones zones, DockZone zone, int count)
    {
        var row = new Grid { MinHeight = 48, Background = Brushes.Transparent, AllowDrop = true };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 12, 8) };
        labels.Children.Add(TextLine(DockZoneName(zone), 13, TextPrimary, FontWeights.SemiBold));
        if (count > 1) labels.Children.Add(DockCaption(Loc.T("拖动以排序", "Drag to reorder")));
        row.Children.Add(labels);

        var adds = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        AddMenu(Loc.T("添加小组件", "Add widget"), DockReplacementItems.AddableWidgets(zones));
        AddMenu(Loc.T("添加工具", "Add tool"), DockReplacementItems.AddableTools(zones, id => DockReplacementTools.Shown(id, _app.Settings)));
        AddMenu(Loc.T("添加 Windows 按钮", "Add Windows button"), DockReplacementItems.AddableWindowsButtons(zones));
        Grid.SetColumn(adds, 1);
        row.Children.Add(adds);

        // A row dropped on the zone's header goes first in the zone (an empty zone has only its header).
        var ids = DockReplacementItems.Of(zones, zone);
        AttachDrop(row, DockItemFormat, top: true, (dragged, _) =>
            DockEdit(s => s.Zones = DockReplacementItems.MoveBefore(s.Zones, dragged, zone, ids.Count > 0 ? ids[0] : null), rebuild: true));
        return row;

        void AddMenu(string title, IReadOnlyList<string> offered)
        {
            if (offered.Count == 0) return;
            var button = DockMenuButton(title, offered.Select(id => (DockItemInfo.Name(id), (Action)(() =>
                DockEdit(s => s.Zones = DockReplacementItems.Add(s.Zones, id, zone), rebuild: true)))).ToList());
            button.Margin = new Thickness(8, 3, 0, 3);
            adds.Children.Add(button);
        }
    }

    // A rounded "+ title" button that opens its options in a list under it, as Crest's Add menus do.
    private Button DockMenuButton(string title, IReadOnlyList<(string Name, Action Pick)> options)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = "", FontFamily = DockSymbols, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        content.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = content, Style = (Style)FindResource("SettingsButton") };
        AutomationProperties.SetName(button, title);

        var list = new StackPanel { Margin = new Thickness(4) };
        var popup = new Popup
        {
            PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade, VerticalOffset = 4,
            Child = new Border
            {
                Background = UI.Brush(_palette.Card), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), MinWidth = 220,
                Child = new ScrollViewer { Content = list, MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            },
        };
        foreach (var (name, pick) in options)
        {
            var item = new Button { Style = (Style)FindResource("SettingsNav"), Content = TextLine(name, 12.5, TextPrimary), HorizontalContentAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(item, name);
            item.Click += (_, _) => { popup.IsOpen = false; pick(); };
            list.Children.Add(item);
        }
        button.Click += (_, _) => popup.IsOpen = true;
        return button;
    }

    private FrameworkElement DockItemRow(DockZone zone, string id, bool first, bool last)
    {
        var row = new Grid { MinHeight = 40, Background = Brushes.Transparent, AllowDrop = true, Cursor = Cursors.SizeAll };
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), new GridLength(28), new GridLength(24), new GridLength(24), GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        AutomationProperties.SetName(row, DockItemInfo.Name(id));

        Add(0, new TextBlock { Text = "", FontFamily = DockSymbols, FontSize = 12, Foreground = UI.Brush(TextTertiary), Margin = new Thickness(0, 0, 10, 0) });
        Add(1, new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 15, Foreground = UI.Brush(TextSecondary), Margin = new Thickness(0, 0, 12, 0) });
        var labels = new StackPanel { Margin = new Thickness(0, 6, 12, 6) };
        var name = TextLine(DockItemInfo.Name(id), 13, TextPrimary); name.TextTrimming = TextTrimming.CharacterEllipsis;
        labels.Children.Add(name);
        if (id == "start")
            labels.Children.Add(DockCaption(Loc.T("开始菜单在 Windows 放置的位置打开，取决于其任务栏的对齐方式。",
                "Start opens where Windows puts it, depending on the alignment of its taskbar.")));
        // As Crest's Items: the item's own switches beside its name, then what it shows nothing without.
        var d = _app.DockReplacement.Settings;
        var toggles = WidgetToggles(d, id);
        if (toggles.Count > 0)
        {
            var line = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var (title, value, set, enabled) in toggles)
            {
                var box = new CheckBox { Style = (Style)FindResource("SettingsToggle"), IsChecked = value, IsEnabled = enabled, Padding = new Thickness(0), LayoutTransform = new ScaleTransform(0.8, 0.8), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(box, title);
                box.Checked += (_, _) => DockEdit(_ => set(true), rebuild: true); box.Unchecked += (_, _) => DockEdit(_ => set(false), rebuild: true);
                var word = TextLine(title, 11.5, TextSecondary); word.Margin = new Thickness(0, 0, 4, 0); word.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0), Children = { word, box } });
            }
            labels.Children.Add(line);
        }
        string? note = id.StartsWith(DockReplacementItems.ToolPrefix, StringComparison.Ordinal) && !DockReplacementTools.Shown(id, _app.Settings)
            ? Loc.T("岛中已关闭", "Off in the island") : WidgetNeeds(d, id);
        if (note is not null) labels.Children.Add(DockCaption(note));
        Add(2, labels);
        if (DockReplacementItems.IsRemovable(id))
            Add(3, DockGlyphButton("", Loc.T("移除", "Remove"), true, () => DockEdit(s => s.Zones = DockReplacementItems.Remove(s.Zones, id), rebuild: true)));
        Add(4, DockGlyphButton("", Loc.T("上移", "Move up"), !first, () => DockEdit(s => s.Zones = DockReplacementItems.Step(s.Zones, id, -1), rebuild: true)));
        Add(5, DockGlyphButton("", Loc.T("下移", "Move down"), !last, () => DockEdit(s => s.Zones = DockReplacementItems.Step(s.Zones, id, 1), rebuild: true)));
        var zones = Enum.GetValues<DockZone>();
        var move = ProfileCombo(Loc.T("区域", "Zone"), zones.Select(DockZoneName).ToList(), Array.IndexOf(zones, zone),
            i => DockEdit(s => s.Zones = DockReplacementItems.MoveTo(s.Zones, id, zones[i]), rebuild: true), width: 130);
        move.Margin = new Thickness(8, 0, 0, 0);
        Add(6, move);

        AttachDrag(row, DockItemFormat, id);
        AttachDrop(row, DockItemFormat, top: null, (dragged, upper) =>
        {
            var ids = DockReplacementItems.Of(_app.DockReplacement.Settings.Zones, zone);
            int at = ids.IndexOf(id);
            string? before = upper ? id : at + 1 < ids.Count ? ids[at + 1] : null;
            // Dropped just below its own row, or just above the next one, it stays.
            if (before == dragged) return;
            DockEdit(s => s.Zones = DockReplacementItems.MoveBefore(s.Zones, dragged, zone, before), rebuild: true);
        });
        return row;

        void Add(int column, FrameworkElement child)
        {
            child.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(child, column);
            row.Children.Add(child);
        }
    }

    // Makes `target` take a dragged row of `format`: a line on the edge it goes to while dragging, then `drop` with the dragged key and
    // whether it went on the upper half (always the upper with `top` true, as a zone's header).
    private void AttachDrop(Grid target, string format, bool? top, Action<string, bool> drop)
    {
        var line = new Border { Height = 2, Background = (Brush)FindResource("SettingsAccent"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        Grid.SetColumnSpan(line, Math.Max(1, target.ColumnDefinitions.Count));
        target.Children.Add(line);

        bool Upper(DragEventArgs e) => top ?? e.GetPosition(target).Y < target.ActualHeight / 2;
        target.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(format) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
            if (e.Effects == DragDropEffects.None) return;
            line.VerticalAlignment = Upper(e) && top is null ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            line.Visibility = Visibility.Visible;
        };
        target.DragLeave += (_, _) => line.Visibility = Visibility.Collapsed;
        target.Drop += (_, e) =>
        {
            line.Visibility = Visibility.Collapsed;
            if (e.Data.GetData(format) is not string dragged) return;
            e.Handled = true;
            bool upper = Upper(e);
            // After the drag returns: rebuilding the page inside the drop would remove the row being dragged.
            Dispatcher.BeginInvoke(() => drop(dragged, upper));
        };
    }

    // Starts dragging `row` with `key` once the pointer moves past the system's distance from a press outside its buttons and menus.
    private void AttachDrag(Grid row, string format, string key)
    {
        row.PreviewMouseLeftButtonDown += (_, e) => _dockDragFrom = InControl(e.OriginalSource) ? null : e.GetPosition(row);
        row.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dockDragFrom is not { } from) return;
            var now = e.GetPosition(row);
            if (Math.Abs(now.Y - from.Y) < SystemParameters.MinimumVerticalDragDistance &&
                Math.Abs(now.X - from.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            _dockDragFrom = null;
            row.Opacity = 0.5;
            DragDrop.DoDragDrop(row, new DataObject(format, key), DragDropEffects.Move);
            row.Opacity = 1;
        };
    }

    private static bool InControl(object source)
    {
        for (var node = source as DependencyObject; node is not null; node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
            if (node is ButtonBase or ComboBox or Popup) return true;
        return false;
    }

    private Button DockGlyphButton(string glyph, string name, bool enabled, Action action)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = glyph, FontFamily = DockSymbols, FontSize = 11 },
            Style = (Style)FindResource("SettingsGlyphButton"), Width = 24, Height = 24, IsEnabled = enabled, Opacity = enabled ? 1 : 0.35,
            ToolTip = name,
        };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        return button;
    }

    private void DockImportCard(DockReplacementSettings d)
    {
        var import = new List<FrameworkElement>
        {
            Row(Loc.T("以前的 Dock 配置", "Previous Dock configuration"), ActionButton(Loc.T("导入", "Import"),
                () => DockEdit(settings => DockReplacementImport.Import(settings, _app.DockSettings), rebuild: true)),
                DockCaption(Loc.T("从之前的 Dock 导入固定应用和布局。", "Imports pins and layouts from the previous Dock."))),
        };
        if (d.ImportedProfiles.Count > 0)
        {
            int chosen = 0;
            import.Add(Row(Loc.T("已导入的布局", "Imported layout"),
                ProfileCombo(Loc.T("已导入的布局", "Imported layout"), d.ImportedProfiles.Select(p => p.Name).ToList(), 0, i => chosen = i)));
            import.Add(Row(Loc.T("应用布局", "Apply layout"), ActionButton(Loc.T("应用", "Apply"),
                () => DockEdit(settings => DockReplacementImport.ApplyProfile(settings, settings.ImportedProfiles[Math.Min(chosen, settings.ImportedProfiles.Count - 1)]), rebuild: true))));
        }
        DockCard(import);
    }
}
