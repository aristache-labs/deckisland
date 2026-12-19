using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// Settings → Dock → Apps and windows, after Crest's TaskbarApps: how the apps' buttons combine, the pinned apps in the bar's order
// (drag, Move up, Move down, Remove), Import from Windows, End task, the middle click and the window count.
public sealed partial class SettingsWindow
{
    private const string DockPinFormat = "DeckIsland.DockPin";

    private void DockApps(DockReplacementSettings d)
    {
        var pins = DockReplacementPins.Shown(d);
        var rows = new List<FrameworkElement>
        {
            DockChoice(Loc.T("合并任务栏按钮并隐藏标签", "Combine taskbar buttons and hide labels"), d.Combine, v => d.Combine = v,
                Loc.T("从不：每个窗口有自己带标题的按钮。空间不足时：直到空间用完。", "Never: each window has a button of its own with its title. When taskbar is full: until the room runs out."),
                c => c switch { DockAppCombining.Always => Loc.T("始终", "Always"), DockAppCombining.WhenFull => Loc.T("空间不足时", "When taskbar is full"), _ => Loc.T("从不", "Never") }),
            DockSwitch(Loc.T("显示所有桌面上的窗口", "Show windows from all desktops"), d.AllVirtualDesktops, v => d.AllVirtualDesktops = v,
                Loc.T("点击其他桌面上的窗口会切换到该桌面。", "A click on a window of another desktop switches to it.")),
            DockPinsHeader(pins),
        };
        for (int i = 0; i < pins.Count; i++) rows.Add(DockPinRow(pins[i], i == 0, i == pins.Count - 1));
        rows.Add(Row(Loc.T("Windows 任务栏应用", "Windows taskbar apps"), ActionButton(Loc.T("从 Windows 导入", "Import from Windows"), () => ImportWindowsPins(pins.Count)),
            DockCaption(Loc.T("用 Windows 任务栏上的应用替换固定的应用。", "Replaces the pinned apps with the ones on the Windows taskbar."))));
        rows.Add(DockSwitch(Loc.T("应用菜单中显示结束任务", "End task in the app menu"), d.EndTask, v => d.EndTask = v,
            Loc.T("立即结束应用，不保存。", "Ends the app at once, without saving.")));
        rows.Add(DockChoice(Loc.T("鼠标中键", "Middle click"), d.MiddleClick, v => d.MiddleClick = v, null,
            m => m switch { DockMiddleClick.NewInstance => Loc.T("新窗口", "New instance"), DockMiddleClick.Close => Loc.T("关闭", "Close"), _ => Loc.T("无", "Nothing") }));
        rows.Add(DockSwitch(Loc.T("显示窗口数量", "Show the number of windows"), d.WindowCount, v => d.WindowCount = v));
        DockGeneralSection(Loc.T("任务栏按钮", "Taskbar buttons"), Loc.T("打开的窗口在栏上的显示方式。", "How open windows are shown on the bar."),
            rows.Take(2).Concat(rows.Skip(pins.Count + 4)));
        var pinned = CardFrame(Loc.T("固定的应用", "Pinned apps"), "", null, null, body: true);
        foreach (var row in rows.Skip(2).Take(pins.Count + 2)) pinned.Children.Add(row);
    }

    private FrameworkElement DockPinsHeader(IReadOnlyList<DockPin> pins)
    {
        var header = new Grid { MinHeight = 44, Background = Brushes.Transparent, AllowDrop = true };
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 12, 8) };
        labels.Children.Add(TextLine(Loc.T("固定的应用", "Pinned apps"), 13, TextPrimary, FontWeights.SemiBold));
        labels.Children.Add(DockCaption(pins.Count > 0 ? Loc.T("拖动以排序", "Drag to reorder")
            : Loc.T("从开始菜单、在栏上右键点击应用，或把应用拖到栏上来固定。", "Pin from Start, with a right-click on an app on the bar, or by dragging it onto the bar.")));
        header.Children.Add(labels);
        // A pin dropped on the heading goes first.
        AttachDrop(header, DockPinFormat, top: true, (dragged, _) => MovePin(dragged, pins.Count > 0 ? pins[0] : null));
        return header;
    }

    private FrameworkElement DockPinRow(DockPin pin, bool first, bool last)
    {
        var row = new Grid { MinHeight = 36, Background = Brushes.Transparent, AllowDrop = true, Cursor = Cursors.SizeAll };
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), new GridLength(24), new GridLength(24), new GridLength(28) })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        AutomationProperties.SetName(row, pin.Name);

        Add(0, new TextBlock { Text = "", FontFamily = DockSymbols, FontSize = 12, Foreground = UI.Brush(TextTertiary), Margin = new Thickness(0, 0, 10, 0) });
        FrameworkElement icon = DockAppWindows.Icon(pin.Path, 32) is { } source
            ? new Image { Source = source, Width = 18, Height = 18 }
            : new TextBlock { Text = "", FontFamily = DockSymbols, FontSize = 15, Foreground = UI.Brush(TextSecondary) };
        icon.Margin = new Thickness(0, 0, 12, 0);
        Add(1, icon);
        var name = TextLine(pin.Name, 13, TextPrimary); name.TextTrimming = TextTrimming.CharacterEllipsis;
        Add(2, name);
        Add(3, DockGlyphButton("", Loc.T("上移", "Move up"), !first, () => EditPins(pins => DockReplacementPins.Step(pins, pin, -1))));
        Add(4, DockGlyphButton("", Loc.T("下移", "Move down"), !last, () => EditPins(pins => DockReplacementPins.Step(pins, pin, 1))));
        Add(5, DockGlyphButton("", Loc.T("取消固定", "Unpin"), true, () => EditPins(pins => DockReplacementPins.Remove(pins, pin))));

        AttachDrag(row, DockPinFormat, pin.Path);
        AttachDrop(row, DockPinFormat, top: null, (dragged, upper) =>
        {
            var pins = DockReplacementPins.Shown(_app.DockReplacement.Settings);
            int at = pins.ToList().IndexOf(pin);
            MovePin(dragged, upper ? pin : at + 1 < pins.Count ? pins[at + 1] : null);
        });
        return row;

        void Add(int column, FrameworkElement child)
        {
            child.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(child, column);
            row.Children.Add(child);
        }
    }

    private void MovePin(string path, DockPin? before)
    {
        if (DockReplacementPins.Shown(_app.DockReplacement.Settings).FirstOrDefault(p => p.Path == path) is not { } pin || pin == before) return;
        EditPins(pins => DockReplacementPins.MoveBefore(pins, pin, before));
    }

    // The first edit saves the shown list (the Windows pins until then) as the bar's own.
    private void EditPins(Func<IReadOnlyList<DockPin>, List<DockPin>> edit) =>
        DockEdit(s => s.Pins = edit(DockReplacementPins.Shown(s)), rebuild: true);

    // Windows' pins replace the list; a list that is not empty is replaced only once confirmed, and an empty answer leaves it.
    private void ImportWindowsPins(int current)
    {
        List<DockPin> pins;
        try { pins = DockAppWindows.TaskbarPins(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Confirm(Loc.T("从 Windows 导入", "Import from Windows"), Loc.T("无法读取 Windows 任务栏的固定应用。", "Could not read the Windows taskbar's pinned apps."), Loc.T("确定", "OK"), danger: false);
            return;
        }
        if (pins.Count == 0)
        {
            Confirm(Loc.T("从 Windows 导入", "Import from Windows"), Loc.T("Windows 任务栏上没有固定的应用。", "The Windows taskbar has no pinned apps."), Loc.T("确定", "OK"), danger: false);
            return;
        }
        if (current > 0 && !Confirm(Loc.T("从 Windows 导入", "Import from Windows"),
                Loc.T($"用 Windows 任务栏上的 {pins.Count} 个应用替换这 {current} 个固定的应用？", $"Replace these {current} pinned apps with the {pins.Count} on the Windows taskbar?"),
                Loc.T("替换", "Replace"))) return;
        DockEdit(s => { s.Pins = pins; s.WindowsPins = pins; }, rebuild: true);
    }
}
