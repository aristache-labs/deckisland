using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DeckIsland.Core;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    // The unit of the network figures. It is not only the widget's: the System monitor tab and the collapsed strip use it too,
    // which the row says.
    private void MonitorOptions()
    {
        var units = new UniformGrid { Columns = 2, Width = 150 };
        foreach (var (megabits, name) in new[] { (false, "MB/s"), (true, "Mbps") })
        {
            var choice = new RadioButton { Style = (Style)FindResource("SettingsSegment"), Content = name, IsChecked = S.NetworkMegabits == megabits, GroupName = "NetworkSpeed" };
            AutomationProperties.SetName(choice, Loc.T("网速单位 ", "Network speed ") + name);
            choice.Checked += (_, _) => Change(s => s.NetworkMegabits = megabits);
            units.Children.Add(choice);
        }
        SectionTitle(WidgetLayout.Name(WidgetKind.Monitor), description: Loc.T("CPU、GPU、内存和网络，一眼看清。", "CPU, GPU, memory and network at a glance."));
        Group(Describe(Row(Loc.T("网速", "Network speed"), SegmentBorder(units)), Loc.T("兆字节每秒（像文件下载那样）或兆比特每秒（像测速和宽带套餐那样）。同样用于系统监控页和收起时的状态条。",
            "Megabytes a second (as file downloads do) or megabits a second (as speed tests and internet plans do). Applies to the widget, the System monitor tab and the collapsed strip.")));
    }

    // What the Screen time widget and page keep, said plainly, and a way to delete all of it.
    private void ScreenTimeOptions()
    {
        var delete = Outline(new Button { Content = Loc.T("删除", "Delete") });
        AutomationProperties.SetName(delete, Loc.T("删除所有屏幕使用时间", "Delete all Screen Time"));
        void Show() => delete.IsEnabled = S.ScreenTimeApps.Count > 0 || S.ScreenTimeHistory.Count > 0;
        delete.Click += (_, _) =>
        {
            if (!Confirm(Loc.T("删除屏幕使用时间", "Delete Screen Time"), Loc.T("所有日期已统计的屏幕使用时间都会被删除，无法恢复。统计会从现在重新开始。",
                "Screen Time counted on every day is deleted and cannot be restored. Counting starts again from now."), Loc.T("删除", "Delete"))) return;
            _app.ResetScreenTime();
            Show();
        };
        Show();
        // What is counted, then the one action: deleting every day's data, not only today's.
        SectionTitle(WidgetLayout.Name(WidgetKind.ScreenTime), description: Loc.T("今天每小时的使用情况和最常用的两个应用；点击可查看每天、每周和最近 30 天。小组件放在岛上时统计。",
            "Hourly activity and the top two apps today; open it for daily, weekly and 30-day views. Counted while the widget is on the island."), help: () => Loc.T("小组件显示今天每小时的使用情况和最常用的两个应用。点击查看每天、每周和最近 30 天的记录。小组件放在岛上或屏幕使用时间页打开显示时统计：你在键盘前时，哪个应用的窗口在最前面，按小时记录。不读取窗口标题或网页，两分钟没有键盘或鼠标操作不计入。数据只保存在这台电脑上，保留 30 天。",
                "The widget shows hourly activity and the top two apps today. Open it for daily, weekly and 30-day views. Counted while the widget is on the island or the Screen Time page is shown: which app's window is in front while you are at the keyboard, hour by hour. No window titles or web pages are read, and two minutes without keyboard or mouse do not count. It stays on this PC for 30 days."));
            Group(Describe(Row(Loc.T("删除屏幕使用时间", "Delete Screen Time"), delete), Loc.T("删除所有日期的数据，不只是今天。", "Deletes every day's data, not only today's.")));
    }
}
