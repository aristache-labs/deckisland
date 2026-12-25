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
        var others = d.Displays == DockDisplays.All ? Native.Displays.Current().Where(display => !display.Primary).ToList() : [];
        bool separate = others.Count > 0 && d.OtherWidgets == DockOtherWidgets.Different;
        if (separate) DockScreenHeading(Loc.T("主屏幕", "Main screen"), Loc.T("把项目拖到另一个屏幕即可移过去。", "Drag an item to another screen to move it there."));
        DockZoneCards(d, null);
        if (separate)
            foreach (var display in others)
            {
                DockScreenHeading($"{display.Name} ({display.Bounds.Width:0} × {display.Bounds.Height:0})", null);
                DockZoneCards(d, display.Device);
            }
        else if (others.Count > 0)
        {
            var devices = others.Select(display => display.Device).ToList();
            var arrange = ActionButton(Loc.T("单独设置", "Arrange separately"), () => DockEdit(s => s.ArrangeSeparately(devices), rebuild: true));
            arrange.HorizontalAlignment = HorizontalAlignment.Left;
            Outer.Children.Add(StatusBox(BoxTone.Neutral, Loc.T("其他屏幕", "Other screens"), d.OtherWidgets == DockOtherWidgets.Same
                ? Loc.T("它们的栏显示与主屏幕相同的小组件。", "Their bars show the same widgets as the main screen.")
                : Loc.T("它们的栏不显示小组件。", "Their bars show no widgets.")));
            Outer.Children.Add(arrange);
        }
        if (d.Shape == DockBarShape.Capsule)
            Outer.Children.Add(StatusBox(BoxTone.Neutral, Loc.T("胶囊", "Capsule"), Loc.T("胶囊形状会把三个区域在中间排成一行：左、中、右。这里的区域保持不变。",
                "As a capsule, the taskbar lines the three areas up in the middle: left, center, right. The areas here stay as they are.")));
    }

    private void DockScreenHeading(string title, string? note)
    {
        var heading = TextLine(title, 18, TextPrimary, FontWeights.Bold); heading.Margin = new Thickness(4, 8, 0, note is null ? 12 : 4);
        Outer.Children.Add(heading);
        if (note is null) return;
        var line = DockCaption(note); line.Margin = new Thickness(4, 0, 0, 12); Outer.Children.Add(line);
    }

    // A screen is null for the main one; a dragged row carries the screen it left and its item.
    private void DockDrop(string dragged, string? to, DockZone zone, string? before)
    {
        var parts = dragged.Split('\u001f');
        string? from = parts[0].Length == 0 ? null : parts[0];
        if (from == to && before == parts[1]) return;
        DockEdit(s => s.MoveItem(from, to, parts[1], zone, before), rebuild: true);
    }

    private void DockZonesEdit(string? screen, Func<DockZones, DockZones> change) =>
        DockEdit(s => s.SetZones(screen is null, screen ?? "", change(s.ShownOn(screen))), rebuild: true);

    private void DockZoneCards(DockReplacementSettings d, string? screen)
    {
        foreach (var zone in Enum.GetValues<DockZone>())
        {
            var ids = DockReplacementItems.Of(d.ShownOn(screen), zone);
            string count = Loc.T($"{ids.Count} 项", Loc.Count(ids.Count, "item", "items"));
            var body = CardFrame(DockZoneName(zone), Loc.T("拖动以排序", "Drag to reorder"), DockZoneActions(d.ShownOn(screen), screen, zone), null, body: true, badge: CountPill(count));
            HeadingDrop(body, DockItemFormat, dragged => DockDrop(dragged, screen, zone, ids.Count > 0 ? ids[0] : null));
            var rows = new List<FrameworkElement>();
            for (int i = 0; i < ids.Count; i++) rows.Add(DockItemRow(screen, zone, ids[i], i == 0, i == ids.Count - 1));
            CardRows(body, rows);
        }
    }

    private FrameworkElement DockZoneActions(DockZones zones, string? screen, DockZone zone)
    {
        var adds = new WrapPanel();
        AddMenu(Loc.T("添加小组件", "Add widget"), DockReplacementItems.AddableWidgets(zones));
        AddMenu(Loc.T("添加工具", "Add tool"), DockReplacementItems.AddableTools(zones, id => DockReplacementTools.Shown(id, _app.Settings)));
        AddMenu(Loc.T("添加 Windows 按钮", "Add Windows button"), DockReplacementItems.AddableWindowsButtons(zones)
            .Where(id => screen is null || DockReplacementItems.ShowsOn(id, false, false)).ToList());
        return adds;

        void AddMenu(string title, IReadOnlyList<string> offered)
        {
            if (offered.Count == 0) return;
            var button = DockMenuButton(title, offered.Select(id => (DockItemInfo.Name(id), (Action)(() =>
                DockZonesEdit(screen, z => DockReplacementItems.Add(z, id, zone))))).ToList());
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
        var button = new Button { Content = content, Style = (Style)FindResource("SettingsOutlineButton") };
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

    private FrameworkElement DockItemRow(string? screen, DockZone zone, string id, bool first, bool last)
    {
        var row = new Grid { Background = Brushes.Transparent, AllowDrop = true, Cursor = Cursors.SizeAll, Tag = HalfTile };
        for (int i = 0; i < 3; i++) row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), new GridLength(32), new GridLength(32), new GridLength(32) })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        AutomationProperties.SetName(row, DockItemInfo.Name(id));

        Add(0, 0, DragGlyph());
        var mark = Mark(new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 16, Foreground = UI.Brush(TextPrimary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        mark.Margin = new Thickness(0, 0, 12, 0); Add(0, 1, mark);
        var labels = new StackPanel { Margin = new Thickness(0, 2, 12, 2) };
        // The position stands under the name, so a half-width row keeps room for it; what the item adds stands below both.
        var more = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        var name = TextLine(DockItemInfo.Name(id), 13, TextPrimary, FontWeights.SemiBold); name.TextTrimming = TextTrimming.CharacterEllipsis;
        labels.Children.Add(name);
        if (id == "start")
            more.Children.Add(DockCaption(Loc.T("开始菜单在 Windows 放置的位置打开，取决于其任务栏的对齐方式。",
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
            more.Children.Add(line);
        }
        string? note = id.StartsWith(DockReplacementItems.ToolPrefix, StringComparison.Ordinal) && !DockReplacementTools.Shown(id, _app.Settings)
            ? Loc.T("岛中已关闭", "Off in the island") : WidgetNeeds(d, id);
        if (note is not null) more.Children.Add(DockCaption(note));
        Add(0, 2, labels);
        if (more.Children.Count > 0) { Add(2, 2, more); Grid.SetColumnSpan(more, 4); }
        Add(0, 3, DockGlyphButton("", Loc.T("上移", "Move up"), !first, () => DockZonesEdit(screen, z => DockReplacementItems.Step(z, id, -1))));
        Add(0, 4, DockGlyphButton("", Loc.T("下移", "Move down"), !last, () => DockZonesEdit(screen, z => DockReplacementItems.Step(z, id, 1))));
        if (DockReplacementItems.IsRemovable(id))
        {
            var remove = DockGlyphButton("", Loc.T("移除", "Remove"), true, () => DockZonesEdit(screen, z => DockReplacementItems.Remove(z, id)));
            if (remove.Content is TextBlock glyph) glyph.Foreground = UI.Brush(_palette.Negative);
            Add(0, 5, remove);
        }
        var segs = new UniformGrid { Columns = 3, Width = Loc.IsEnglish ? 174 : 210 };
        foreach (var target in Enum.GetValues<DockZone>())
        {
            var choice = new RadioButton { Style = (Style)FindResource("SettingsSegment"), Content = DockZoneName(target), GroupName = "DockItemZone" + screen + id, IsChecked = target == zone };
            AutomationProperties.SetName(choice, DockItemInfo.Name(id) + " " + DockZoneName(target));
            choice.Checked += (_, _) => { if (target != zone) DockZonesEdit(screen, z => DockReplacementItems.MoveTo(z, id, target)); };
            segs.Children.Add(choice);
        }
        var position = SegmentBorder(segs); position.Margin = new Thickness(0, 6, 0, 0); position.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(position, Loc.T("位置", "Position"));
        Add(1, 2, position); Grid.SetColumnSpan(position, 4);

        AttachDrag(row, DockItemFormat, screen + "\u001f" + id);
        AttachDrop(row, DockItemFormat, top: null, (dragged, upper) =>
        {
            var ids = DockReplacementItems.Of(_app.DockReplacement.Settings.ShownOn(screen), zone);
            int at = ids.IndexOf(id);
            DockDrop(dragged, screen, zone, upper ? id : at + 1 < ids.Count ? ids[at + 1] : null);
        });
        return row;

        void Add(int rowIndex, int column, FrameworkElement child)
        {
            child.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(child, rowIndex);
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
        Grid.SetRowSpan(line, Math.Max(1, target.RowDefinitions.Count));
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
            Style = (Style)FindResource("SettingsGlyphButton"), Width = 30, Height = 30, Padding = new Thickness(0), IsEnabled = enabled, Opacity = enabled ? 1 : 0.35,
            ToolTip = name,
        };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        return button;
    }
}
