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
        DockGeneralSection(Loc.T("任务栏按钮", "Taskbar buttons"), Loc.T("打开的窗口如何合并、计数和点击。", "How open windows are grouped, counted and clicked."),
        [
            DockChoice(Loc.T("合并任务栏按钮并隐藏标签", "Combine taskbar buttons and hide labels"), d.Combine, v => d.Combine = v,
                Loc.T("从不：每个窗口有自己带标题的按钮。空间不足时：直到空间用完。", "Never: each window has a button of its own with its title. When taskbar is full: until the room runs out."),
                c => c switch { DockAppCombining.Always => Loc.T("始终", "Always"), DockAppCombining.WhenFull => Loc.T("空间不足时", "When taskbar is full"), _ => Loc.T("从不", "Never") }),
            DockChoice(Loc.T("鼠标中键", "Middle click"), d.MiddleClick, v => d.MiddleClick = v, Loc.T("中键点击应用按钮时执行的操作。", "What a middle click on an app's button does."),
                m => m switch { DockMiddleClick.NewInstance => Loc.T("新窗口", "New instance"), DockMiddleClick.Close => Loc.T("关闭", "Close"), _ => Loc.T("无", "Nothing") }),
            DockSwitch(Loc.T("显示所有桌面上的窗口", "Show windows from all desktops"), d.AllVirtualDesktops, v => d.AllVirtualDesktops = v,
                Loc.T("点击其他桌面上的窗口会切换到该桌面。", "A click on a window of another desktop switches to it.")),
            DockSwitch(Loc.T("应用菜单中显示结束任务", "End task in the app menu"), d.EndTask, v => d.EndTask = v,
                Loc.T("立即结束应用，不保存。", "Ends the app at once, without saving.")),
            DockSwitch(Loc.T("显示窗口数量", "Show the number of windows"), d.WindowCount, v => d.WindowCount = v),
            DockSwitch(Loc.T("图标背景", "Background behind icons"), d.IconBackground, v => d.IconBackground = v,
                Loc.T("在开始、应用和 Windows 按钮后面显示主题颜色的背景。", "A tile in the theme's colour behind Start, apps and Windows buttons.")),
        ]);
        var rows = new List<FrameworkElement>();
        rows.Add(DockSwitch(Loc.T("指针下的图标放大", "Magnify icons under the pointer"), d.Magnification, v => d.Magnification = v,
            Loc.T("关闭后，图标只会轻微抬起，与系统关闭动画时一样。", "When off, the icons only lift a little, as when the system turns animations off."), rebuild: true));
        if (d.Magnification)
        {
            rows.Add(DockSliderRow(Loc.T("放大大小", "Magnify size"), Loc.T("指针下图标的大小。", "How big the icon under the pointer grows."),
                d.MagnifySize, DockReplacementMotion.MinMagnifySize, DockReplacementMotion.MaxMagnifySize, 10, " %", v => d.MagnifySize = v));
            rows.Add(DockSliderRow(Loc.T("放大范围", "Magnify reach"), Loc.T("每侧随之放大的图标数。", "How many icons on each side grow with it."),
                d.MagnifyReach, DockReplacementMotion.MinMagnifyReach, DockReplacementMotion.MaxMagnifyReach, 1, "", v => d.MagnifyReach = v));
            rows.Add(DockSegment(Loc.T("放大手感", "Magnify feel"), d.MagnifyFeel, v => d.MagnifyFeel = v,
                Loc.T("灵敏：与 Crest 相同。平滑：较慢，无回弹。弹性：明显回弹。", "Snappy: as Crest. Smooth: slower, no bounce. Bouncy: a visible overshoot."),
                f => f switch { DockMagnifyFeel.Smooth => Loc.T("平滑", "Smooth"), DockMagnifyFeel.Bouncy => Loc.T("弹性", "Bouncy"), _ => Loc.T("灵敏", "Snappy") }, 240, 3));
        }
        DockGeneralSection(Loc.T("图标放大", "Icon magnification"), Loc.T("指针经过应用图标时的效果。", "What app icons do as the pointer passes over them."), rows);
        var import = Row(Loc.T("Windows 任务栏应用", "Windows taskbar apps"), ActionButton(Loc.T("从 Windows 导入", "Import from Windows"), () => ImportWindowsPins(pins.Count)),
            DockCaption(Loc.T("用 Windows 任务栏上的应用替换固定的应用。", "Replaces the pinned apps with the ones on the Windows taskbar.")));
        import.Tag = NoDivider;
        rows = pins.Select((pin, i) => DockPinRow(pin, i, i == pins.Count - 1)).ToList();
        if (rows.Count > 0) rows.Add(FooterRule());
        rows.Add(import);
        var body = DockGeneralSection(Loc.T("固定的应用", "Pinned apps"), pins.Count > 0 ? Loc.T("拖动或使用箭头排序。", "Drag to reorder, or use the arrows.")
            : Loc.T("从开始菜单、在栏上右键点击应用，或把应用拖到栏上来固定。", "Pin from Start, with a right-click on an app on the bar, or by dragging it onto the bar."), rows,
            pins.Count > 0 ? CountPill(Loc.T($"已固定 {pins.Count} 个", $"{pins.Count} pinned")) : null);
        body.Margin = new Thickness(20, 0, 20, 20);
        HeadingDrop(body, DockPinFormat, dragged => MovePin(dragged, pins.Count > 0 ? pins[0] : null));
    }

    private FrameworkElement DockPinRow(DockPin pin, int index, bool last)
    {
        var row = new Grid { Background = Brushes.Transparent, AllowDrop = true, Cursor = Cursors.SizeAll, Tag = HalfTile };
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(32), new GridLength(32), new GridLength(32) })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        AutomationProperties.SetName(row, pin.Name);

        Add(0, DragGlyph());
        FrameworkElement icon = DockAppWindows.Icon(pin.Path, 32) is { } source
            ? new Image { Source = source, Width = 18, Height = 18 }
            : new TextBlock { Text = "", FontFamily = DockSymbols, FontSize = 15, Foreground = UI.Brush(TextSecondary) };
        icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
        var mark = Mark(icon); mark.Margin = new Thickness(0, 0, 12, 0);
        Add(1, mark);
        var name = TextLine(pin.Name, 14, TextPrimary, FontWeights.SemiBold); name.TextTrimming = TextTrimming.CharacterEllipsis;
        Add(2, name);
        var number = TextLine((index + 1).ToString(), 11.5, TextTertiary); number.Margin = new Thickness(8, 0, 10, 0);
        Add(3, number);
        Add(4, DockGlyphButton("", Loc.T("上移", "Move up"), index > 0, () => EditPins(pins => DockReplacementPins.Step(pins, pin, -1))));
        Add(5, DockGlyphButton("", Loc.T("下移", "Move down"), !last, () => EditPins(pins => DockReplacementPins.Step(pins, pin, 1))));
        Add(6, DockGlyphButton("", Loc.T("取消固定", "Unpin"), true, () => EditPins(pins => DockReplacementPins.Remove(pins, pin))));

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
