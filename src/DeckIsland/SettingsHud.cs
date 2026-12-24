using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DeckIsland.Core;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    internal const int HudSettingsPage = 23;

    // The HUDs and live activities. The notices' own settings are on the Notices pages (SettingsNotices.cs).
    private void HudSettings()
    {
        var eyes = InlineSlider(Loc.T("护眼休息", "Eye break"), S.BreakEyesMinutes, BreakReminders.MinEyes, BreakReminders.MaxEyes, 5, Loc.T("分钟", "min"), value => Change(s => s.BreakEyesMinutes = (int)value));
        var rest = InlineSlider(Loc.T("长休息", "Longer break"), S.BreakRestMinutes, BreakReminders.MinRest, BreakReminders.MaxRest, 5, Loc.T("分钟", "min"), value => Change(s => s.BreakRestMinutes = (int)value));
        var breaks = Toggle(Loc.T("休息提醒", "Break reminders"), S.BreakReminders, value => { Change(s => s.BreakReminders = value); EnableRow(eyes, value); EnableRow(rest, value); });
        EnableRow(eyes, S.BreakReminders); EnableRow(rest, S.BreakReminders);
        SectionTitle(Loc.T("状态提示", "HUDs"), description: Loc.T("电脑上有变化时，灵动岛给出的简短提示。", "Short readouts when something on your PC changes."));
        Group(
            Describe(InlineSlider(Loc.T("长文本", "Long text"), S.NotificationScrollSeconds, 5, 30, 1, "s", value => Change(s => s.NotificationScrollSeconds = (int)value)),
                Loc.T("文本太长时会滚动一次，提示停留到滚动结束，但最多这么久。", "Text too long to fit scrolls once; the readout stays until it has, but no longer than this.")),
            Describe(Row(Loc.T("游戏模式", "Gaming mode"), GamingChoice()), Loc.T("收起时显示帧率和占用。", "FPS and usage in the collapsed island.")),
            Describe(Toggle(Loc.T("音量", "Volume"), S.HudVolume, value => Change(s => s.HudVolume = value), help: Loc.T("在灵动岛中显示音量变化。", "Show volume changes in the island.")), Loc.T("音量变化时。", "When the volume changes.")),
            Describe(Toggle(Loc.T("亮度", "Brightness"), S.HudBrightness, value => Change(s => s.HudBrightness = value), help: Loc.T("显示屏幕亮度变化（仅限提供背光调节的屏幕）。", "Show screen brightness changes (screens with a backlight control).")), Loc.T("支持背光调节的屏幕。", "Screens with a backlight control.")),
            Describe(Toggle(Loc.T("电池", "Battery"), S.HudBattery, value => Change(s => s.HudBattery = value), help: Loc.T("充电、拔掉电源和低电量。", "Charging, unplugged and low battery.")), Loc.T("充电、拔掉电源和低电量。", "Charging, unplugged and low.")),
            Describe(Toggle(Loc.T("蓝牙设备", "Bluetooth devices"), S.HudBluetooth, value => Change(s => s.HudBluetooth = value),
                help: Loc.T("设备连接与断开，设备报告电量时一并显示。", "Connect and disconnect, with battery level when the device reports one.")), Loc.T("连接与断开。", "Connect and disconnect.")),
            Describe(Toggle(Loc.T("大小写锁定与数字锁定", "Caps Lock and Num Lock"), S.HudLocks, value => Change(s => s.HudLocks = value),
                help: Loc.T("Caps Lock、Num Lock 或 Scroll Lock 开关时显示。", "Show when Caps Lock, Num Lock or Scroll Lock is turned on or off.")), Loc.T("锁定键开关时。", "When a lock key goes on or off.")),
            Describe(Toggle(Loc.T("节能与电源模式", "Energy saver and power mode"), S.HudPowerMode, value => Change(s => s.HudPowerMode = value)),
                Loc.T("节能开关或更改电源模式时。", "When Energy saver turns on or off, or you change the power mode.")),
            Describe(Toggle(Loc.T("网络", "Network"), S.HudNetwork, value => Change(s => s.HudNetwork = value)), Loc.T("断网和恢复时。", "When the internet drops and comes back.")),
            Describe(Toggle(Loc.T("飞行模式", "Airplane mode"), S.HudAirplane, value => Change(s => s.HudAirplane = value)), Loc.T("飞行模式开关时。", "When airplane mode turns on or off.")),
            Describe(Toggle(Loc.T("输出设备", "Output device"), S.HudOutput, value => Change(s => s.HudOutput = value)),
                Loc.T("Windows 把声音切换到其他扬声器或耳机时。", "When Windows moves the sound to other speakers or headphones.")),
            Describe(Toggle(Loc.T("显示器", "Monitors"), S.HudMonitors, value => Change(s => s.HudMonitors = value)),
                Loc.T("连接或断开显示器时，显示刷新率。", "When a monitor is connected or disconnected, with its refresh rate.")),
            Describe(Toggle(Loc.T("Insert 键", "Insert key"), S.HudInsert, value => Change(s => s.HudInsert = value)),
                Loc.T("单独按下时；Shift+Insert 等快捷键不算。", "When pressed alone; shortcuts like Shift+Insert are ignored.")),
            Describe(Toggle(Loc.T("勿扰", "Do not disturb"), S.HudDoNotDisturb, value => Change(s => s.HudDoNotDisturb = value)),
                Loc.T("勿扰开关时。", "When Do not disturb turns on or off.")),
            Describe(Toggle(Loc.T("复制", "Copy"), S.HudCopy, value => Change(s => s.HudCopy = value)),
                Loc.T("复制文本、链接、图片或文件时。", "When you copy text, a link, an image or files.")),
            Describe(breaks, Loc.T("使用一段时间后提醒休息；全屏、通话、录制和勿扰时会等待。", "After a while in use; waits during full-screen apps, calls, recordings and Do not disturb.")), eyes, rest,
            Describe(Toggle(Loc.T("截图", "Screenshots"), S.HudScreenshots, value => Change(s => s.HudScreenshots = value)),
                Loc.T("Windows 保存截图时，单击即可打开。Win+Shift+S 需要在“截图工具”中打开自动保存。", "When Windows saves one; click it to open. Win+Shift+S needs automatic saving on in Snipping Tool.")),
            Describe(Toggle(Loc.T("隐藏 Windows 指示器", "Hide the Windows indicator"), S.HudHideWindows, value => Change(s => s.HudHideWindows = value)),
                Loc.T("运行时隐藏 Windows 的音量和亮度指示器；需要打开音量和亮度。", "Hides Windows' volume and brightness indicator while DeckIsland runs; needs Volume and Brightness on.")),
            Describe(Toggle(Loc.T("全局显示", "Show everywhere"), S.HudEverywhere, value => Change(s => s.HudEverywhere = value)),
                Loc.T("音量、亮度、锁定键、麦克风和复制也显示在全屏应用上方和灵动岛隐藏时。", "Volume, brightness, the lock keys, the microphone and Copy also over full-screen apps and while the island is hidden.")));

        SectionTitle(Loc.T("实时活动", "Live activities"), description: Loc.T("进行中的事情，持续时一直显示。", "Things in progress, shown while they last."));
        var ignored = new StackPanel();
        void Fill()
        {
            ignored.Children.Clear();
            foreach (string name in S.SensorIgnoredApps)
            {
                var remove = ActionButton(Loc.T("移除", "Remove"), () => { Change(s => s.SensorIgnoredApps = [.. s.SensorIgnoredApps.Where(item => item != name)]); Fill(); });
                AutomationProperties.SetName(remove, Loc.T($"移除 {name}", $"Remove {name}"));
                // Built again after each change, so each row takes the card's columns here too.
                ignored.Children.Add(Reflow(Row(name, remove)));
            }
            ignored.Visibility = ignored.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Fill();
        var entry = new TextBox { Style = (Style)FindResource("SettingsField"), Width = 220, Height = 34, MaxLength = 80, Padding = new Thickness(10, 0, 10, 0), FontSize = 12.5, Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetName(entry, Loc.T("要忽略的应用", "App to ignore"));
        void Add()
        {
            string name = entry.Text.Trim();
            if (name.Length == 0) return;
            Change(s => s.SensorIgnoredApps = [.. s.SensorIgnoredApps, name]);
            entry.Clear();
            Fill();
        }
        entry.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Add(); } };
        Group(
            Describe(Toggle(Loc.T("下载", "Downloads"), S.HudDownloads, value => Change(s => s.HudDownloads = value),
                help: Loc.T("显示下载文件夹中正在到达的文件，完成时给出提示。支持任何浏览器。", "Show files arriving in your Downloads folder, and a readout when one finishes. Works with any browser.")), Loc.T("下载文件夹中正在到达的文件。", "Files arriving in Downloads.")),
            Describe(Toggle(Loc.T("传感器指示点", "Sensor indicator"), S.SensorIndicator, value => Change(s => s.SensorIndicator = value),
                help: Loc.T("麦克风、摄像头或屏幕录制开启时，灵动岛上显示一个小点。", "A dot on the island while the microphone, camera or screen capture is live.")), Loc.T("麦克风、摄像头或录屏开启时。", "While the mic, camera or screen capture is live.")),
            new StackPanel { Tag = HalfTile, Children = { SettingLabel(Loc.T("忽略这些应用", "Ignore these apps")),
                Description(Loc.T("在后台一直占用麦克风的应用可以加在这里，这样只有真正使用时才亮点。应用名即进程名，例如 zoom。",
                    "Apps that keep the microphone open in the background can be added here, so only real use lights the dot. Use the program name, like zoom.")),
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0),
                    Children = { entry, Outline(ActionButton(Loc.T("添加应用", "Add app"), Add)) } } } },
            ignored);

    }

    // Gaming mode: off, while an app is full screen, or always.
    private FrameworkElement GamingChoice()
    {
        var modes = new[] { (GamingMode.Off, Loc.T("关闭", "Off")), (GamingMode.FullScreen, Loc.T("全屏时", "In full screen")), (GamingMode.Always, Loc.T("始终", "Always")) };
        var box = new ComboBox { Width = GeneralCombo, Style = (Style)FindResource("SettingsCombo"), ItemsSource = modes.Select(mode => mode.Item2).ToList(),
            SelectedIndex = Math.Max(0, Array.FindIndex(modes, mode => mode.Item1 == S.GamingMode)) };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) Change(s => s.GamingMode = modes[box.SelectedIndex].Item1); };
        AutomationProperties.SetName(box, Loc.T("游戏模式", "Gaming mode"));
        return box;
    }

    private Button Outline(Button button) { button.Style = (Style)FindResource("SettingsOutlineButton"); return button; }


}
