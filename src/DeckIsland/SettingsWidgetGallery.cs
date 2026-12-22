using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    // Every widget as a chip; a click puts it in the next free position or takes it off the island.
    // The number is the position it holds, so the order follows the order the widgets were added in.
    private void WidgetGallery()
    {
        var count = TextLine("", 13, TextSecondary);
        SectionTitle(Loc.T("岛上的小组件", "On the island"), count, description: Loc.T("点击小组件即可添加或移除，数字表示它在岛上的位置。在“展开视图”中选择要显示的标签页。",
            "Click a widget to add or remove it; the number is the position it holds. Choose which tabs appear under Expanded view."));
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(-4, -4, -4, 6), Tag = NoDivider };
        var chips = new List<(WidgetKind Kind, ToggleButton Chip, TextBlock Place)>();
        void Refresh()
        {
            var slots = S.WidgetSlots;
            int used = slots.Count(slot => slot != WidgetKind.Empty);
            count.Text = Loc.T($"已放置 {used} / {slots.Length} 个", $"{used} of {slots.Length} on the island");
            foreach (var (kind, chip, place) in chips)
            {
                int position = Array.IndexOf(slots, kind);
                chip.IsChecked = position >= 0;
                place.Text = position >= 0 ? "#" + (position + 1).ToString(Loc.Culture) : Loc.T("+ 添加", "+ Add");
                AutomationProperties.SetItemStatus(chip, position >= 0 ? place.Text : "");
                // A full island greys out the widgets that are not on it; they come back as soon as one is taken off.
                if (chip.Content is UIElement content) content.Opacity = position < 0 && used >= slots.Length ? .55 : 1;
            }
        }
        foreach (var kind in Enum.GetValues<WidgetKind>().Where(WidgetLayout.Available))
        {
            var place = TextLine("", 12, TextSecondary); place.VerticalAlignment = VerticalAlignment.Center; place.Margin = new Thickness(10, 0, 0, 0);
            var name = TextLine(WidgetLayout.Name(kind), 13.5, TextPrimary, FontWeights.SemiBold);
            name.VerticalAlignment = VerticalAlignment.Center; name.TextTrimming = TextTrimming.CharacterEllipsis;
            var content = new DockPanel();
            DockPanel.SetDock(place, Dock.Right); content.Children.Add(place);
            foreach (string color in WidgetColors(kind))
                content.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = UI.Brush(color), Margin = new Thickness(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center });
            name.Margin = new Thickness(6, 0, 0, 0); content.Children.Add(name);
            var chip = new ToggleButton { Style = (Style)FindResource("SettingsWidgetCard"), Margin = new Thickness(4), Content = content, ToolTip = WidgetNote(kind) };
            AutomationProperties.SetName(chip, WidgetLayout.Name(kind)); AutomationProperties.SetHelpText(chip, WidgetNote(kind));
            // The toggle's own state is set by Refresh from the saved slots, never by the click itself.
            chip.Click += (_, _) =>
            {
                bool changed = ToggleWidget(kind);
                Refresh();
                if (!changed) FullNotice(place);
            };
            chips.Add((kind, chip, place));
            grid.Children.Add(chip);
        }
        grid.SizeChanged += (_, e) => grid.Columns = Math.Clamp((int)(e.NewSize.Width / 260), 1, 4);
        Group(grid);
        Refresh();
    }

    // The color each widget is known by, two for the one that shows several readings.
    private string[] WidgetColors(WidgetKind kind) => kind switch
    {
        WidgetKind.Weather => ["#FFCF5A"], WidgetKind.Monitor => ["#4C8DFF", "#2DD4BF"], WidgetKind.Devices => ["#4FBF7B"], WidgetKind.Quotas => ["#B9A4FF"],
        WidgetKind.Today => ["#F58CC4"], WidgetKind.Clock => [TextPrimary], WidgetKind.Todo => ["#4ADE80"], WidgetKind.Note => ["#FFD666"],
        WidgetKind.ScreenTime => ["#FF8585"], WidgetKind.SunMoon => ["#94A3F8"], _ => ["#FFB547"]
    };

    private ToolTip? _fullNotice;
    private System.Windows.Threading.DispatcherTimer? _fullNoticeTimer;

    // Said beside the plus that was pressed, for a few seconds: the island holds four widgets at most.
    private void FullNotice(FrameworkElement badge)
    {
        if (_fullNotice is not null) _fullNotice.IsOpen = false;
        int most = S.WidgetSlots.Length;
        _fullNotice = new ToolTip
        {
            Content = Loc.T($"已选择 {most} 个小组件，最多只能放 {most} 个。请先移除一个再添加。",
                $"{most} widgets are already selected, and {most} is the most the island holds. Remove one first."),
            PlacementTarget = badge, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, VerticalOffset = -6, StaysOpen = true
        };
        AutomationProperties.SetLiveSetting(_fullNotice, AutomationLiveSetting.Assertive);
        _fullNotice.IsOpen = true;
        _fullNoticeTimer?.Stop();
        _fullNoticeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        var shown = _fullNotice;
        _fullNoticeTimer.Tick += (_, _) => { _fullNoticeTimer?.Stop(); shown.IsOpen = false; };
        _fullNoticeTimer.Start();
    }

    // Adding fills the first free position; removing closes the gap so the numbers stay 1, 2, 3, 4.
    private bool ToggleWidget(WidgetKind kind)
    {
        var slots = S.WidgetSlots;
        var shown = slots.Where(slot => slot != WidgetKind.Empty).ToList();
        if (!shown.Remove(kind))
        {
            if (shown.Count >= slots.Length) return false;
            shown.Add(kind);
        }
        Change(s => s.WidgetSlots = [.. shown, .. Enumerable.Repeat(WidgetKind.Empty, slots.Length - shown.Count)]);
        return true;
    }

    private static string WidgetNote(WidgetKind kind) => kind switch
    {
        WidgetKind.Weather => Loc.T("当前天气，以及今天的最低和最高气温。", "Current conditions with today's low and high."),
        WidgetKind.Monitor => Loc.T("CPU、GPU、内存和网络，一眼看清。", "CPU, GPU, memory and network at a glance."),
        WidgetKind.Devices => Loc.T("查看设备电量和充电状态，点击低电量提示定位设备。", "Check battery levels and charging status. Select a low battery alert to find the device."),
        WidgetKind.Quotas => Loc.T("切换应用，查看配额和重置时间。", "Switch providers to see quota levels and reset times."),
        WidgetKind.Today => Loc.T("查看本周的日程、待办和便签。点击日期打开日程。", "See events, to-dos and notes for the week. Select a date to open the planner."),
        WidgetKind.Clock => Loc.T("你的时间，外加最多三个城市。", "Your time, plus up to three cities."),
        WidgetKind.Todo => Loc.T("勾选圆圈完成待办，点击标题在日程中查看。", "Check the circle to finish a to-do. Select its title to open it in the planner."),
        WidgetKind.Note => Loc.T("预览今天的便签，点击在日程中编辑。", "Preview today's note. Click to edit it in the planner."),
        WidgetKind.SunMoon => Loc.T("所在地的日出和日落，以及今晚的月相。", "Sunrise and sunset where you are, and tonight's moon phase."),
        WidgetKind.Progress => Loc.T("今天、本周、本月和今年已经过去了多少。", "How much of today, this week, this month and this year has passed."),
        WidgetKind.ScreenTime => Loc.T("今天每个应用在前台多久，只在这台电脑上统计和保存。", "How long each app was in front today, counted and kept on this PC only."),
        _ => ""
    };
}
