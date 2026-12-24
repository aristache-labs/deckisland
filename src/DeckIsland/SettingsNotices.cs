using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.Notices;
using DeckIsland.Native;

namespace DeckIsland;

// Ported from BrimDeck (Apache-2.0), SettingsNotices.cs: the General page of the "通知" group (NoticesSettingsPage), in this
// order: the collapsed widget of unread notices (whether Windows lets DeckIsland read notifications is on the Apps page,
// SettingsNotices.Apps.cs), how the two levels look, 闪动 (level 2) and 常驻 (level 3) (level 1 is DeckIsland's own and
// fixed; the levels themselves are fixed, NoticeLevels.Resolve), the sounds' volume, the quiet times and the history. Whether
// notices show at all is each profile's switch under 收起外观 (NoticeIslandSection). Source states change while a page is open
// (access granted, a pause running out); their lines follow NoticeCenter.Changed without rebuilding the page.
public sealed partial class SettingsWindow
{
    internal const int NoticesSettingsPage = 30;
    private readonly List<Action> _noticeStatusLines = [];

    private static string LevelTitle(NoticeLevel level) => level == NoticeLevel.Persistent ? Loc.T("常驻", "Stay") : Loc.T("闪动", "Flash");

    // What a level's card is for: which notices use it.
    private static string LevelAbout(NoticeLevel level) => level == NoticeLevel.Persistent
        ? Loc.T("来电、提醒等需要处理的通知，处理前持续提示", "Calls, reminders and other notices that need handling, shown until handled")
        : Loc.T("新消息等普通通知，提示一次后恢复原样", "Everyday notices such as new messages, shown once");

    // The levels whose looks the settings offer; level 1 is DeckIsland's own and looks the same always.
    private static readonly NoticeLevel[] Levels = [NoticeLevel.Glow, NoticeLevel.Persistent];

    private void NoticesPage()
    {
        var center = _app.Notices;
        _noticeStatusLines.Clear();
        NoticeIslandOffRow();
        NoticeStripSection();
        foreach (var level in Levels)
        {
            string sample = Loc.T("发送示例", "Send a sample");
            var test = ActionButton(sample, () => center.SendTest(level));
            AutomationProperties.SetName(test, sample + " " + LevelTitle(level));
            SectionTitle(LevelTitle(level), test, description: LevelAbout(level));
            Group([.. LevelRows(level, S.NoticeStyles.For(level), change => Change(s => change(s.NoticeStyles.For(level))), level.ToString())]);
        }
        NoticeSoundSection(center);
        NoticeQuietSection(center);
        NoticeHistorySection(center);
        WatchNotices(center);
    }

    // Whether arriving notices show on the collapsed island: each profile's switch, under 收起外观 (Compact). Independent of the
    // notices page under 展开外观; either one receives notices.
    private void NoticeIslandSection()
    {
        SectionTitle(Loc.T("通知", "Notices"), description: Loc.T("收到通知时在灵动岛上提示。", "Arriving notices on the island."));
        Group(Toggle(Loc.T("提示新通知", "Show new notices"), S.NoticeIsland, value => Change(s => s.NoticeIsland = value),
            help: Loc.T("收到通知时，在刘海、胶囊或指示条上按“通知 › 通用”中的样式显示。每块屏幕按自己使用的配置决定是否显示。与“展开外观”中的通知页互不影响。",
                "Shows an arriving notice on the notch, capsule or indicator, with the styles under Notices › General. Each screen follows the profile it uses. Independent of the notices page under Expanded view.")));
    }

    // The profile in use shows no notices on its island: said at the top of the page whose levels decide how they look, with the
    // page where the switch is.
    private void NoticeIslandOffRow()
    {
        if (S.NoticeIsland) return;
        var note = TextLine(Loc.T("使用这份配置的屏幕不显示提示，可在“收起外观”中开启", "Screens using this profile show no notices; turn it on under Collapsed view"), 11.5, TextSecondary);
        Group(Row(Loc.T("当前配置未开启“提示新通知”", "\"Show new notices\" is off in this profile"), ActionButton(Loc.T("收起外观", "Collapsed view"), () => ShowPage(1)), note));
    }

    // The collapsed widget of unread notices: switched on for the notch and the capsule under 收起外观 › 显示内容, set here. Last,
    // whether hovering a notice leaves the panel closed (DeckSettings.NoticeHoverStays), which a panel that opens on a click does
    // not need.
    private void NoticeStripSection()
    {
        SectionTitle(Loc.T("收起外观", "Collapsed view"), description: Loc.T("收到通知时收起的灵动岛显示什么。", "What the collapsed island shows while notices arrive."));
        Group(Toggle(Loc.T("显示应用图标", "Show app icons"), S.NoticeStripIcons, value => Change(s => s.NoticeStripIcons = value),
                help: Loc.T("在未读数量前显示应用图标，最多 5 个。关闭后显示铃铛。", "Shows up to 5 app icons before the unread count. Off, a bell shows.")),
            Toggle(Loc.T("显示 Agent 会话", "Show agent sessions"), S.NoticeStripAgents, value => { Change(s => s.NoticeStripAgents = value); ShowPage(NoticesSettingsPage); },
                help: Loc.T("显示 Agent 正在运行、等待处理和刚完成的会话。", "Shows the agents' sessions that are working, waiting for you or just finished.")),
            Toggle(Loc.T("合并为一组", "Stack as one group"), S.NoticeAgentsMerged, value => Change(s => s.NoticeAgentsMerged = value), enabled: S.NoticeStripAgents,
                help: Loc.T("Agent 会话与应用图标放在同一组。关闭后分为两组，Agent 在前。", "Puts the agents' sessions and the app icons in one group. Off, two groups, the agents first.")),
            Toggle(Loc.T("有通知时悬停不展开", "No hover expand during a notice"), S.NoticeHoverStays, value => Change(s => s.NoticeHoverStays = value), enabled: !S.ClickToExpand,
                help: Loc.T("仅在悬停展开时生效。有通知时，鼠标移到刘海或胶囊上不会展开面板，可以直接点击上面的“打开”按钮打开应用。通知消失后恢复悬停展开。",
                    "Works only when the panel opens on hover. While a notice shows, hovering the notch or capsule does not open the panel, so its \"Open\" button can be clicked to open the app. Hovering opens the panel again once the notice is gone.")));
    }

    // The rows of one level's look (style): the effect, the backlight's color, how long level 2 stays or level 3's longest stay
    // (the same for every application), and the sound. edit saves a change to the look; the rows stay as they are, so the control
    // just used keeps its place and focus. name tells the rows of the two levels apart for screen readers and the segment groups.
    private List<FrameworkElement> LevelRows(NoticeLevel level, NoticeStyle style, Action<Action<NoticeStyle>> edit, string name)
    {
        var rows = new List<FrameworkElement>
        {
            // The backlight, the liquid, or both (NoticeStyle.Liquid and Light).
            NoticeChoice<(bool Liquid, bool Light)>(Loc.T("效果", "Effect"), "NoticeEffect" + name, (style.Liquid, style.Light || !style.Liquid),
                [((false, true), Loc.T("辉光", "Glow")), ((true, false), Loc.T("液态", "Liquid")), ((true, true), Loc.T("辉光 + 液态", "Glow + liquid"))],
                // "Glow + liquid" needs a little more to stay on one line.
                value => edit(s => { s.Liquid = value.Liquid; s.Light = value.Light; }), Loc.IsEnglish ? 312 : 280),
            LightRow(style, edit, name)
        };
        if (level != NoticeLevel.Persistent)
            rows.Add(InlineSlider(Loc.T("停留时间", "Shown for"), style.Seconds, 0, 0, 1, Loc.T(" 秒", " s"), value => edit(s => s.Seconds = value), steps: NoticeStyle.SecondsSteps));
        else
            rows.Add(InlineSlider(Loc.T("最长停留", "Stays at most"), S.NoticeStaySeconds, DeckSettings.MinNoticeStay, DeckSettings.MaxNoticeStay, 10, Loc.T(" 秒", " s"),
                value => Change(s => s.NoticeStaySeconds = (int)Math.Round(value))));
        string sound = Loc.T("提示音", "Sound") + " " + name + " " + LevelTitle(level);
        var combo = SoundCombo(level, style, edit, sound, out var chosen);
        var play = IconButton(PlayIcon, Loc.T("播放：", "Play: ") + sound, () => _app.Notices.Sounds.Once(chosen()));
        play.Margin = new Thickness(8, 0, 0, 0);
        rows.Add(Row(Loc.T("提示音", "Sound"), new StackPanel { Orientation = Orientation.Horizontal, Children = { combo, play } }));
        return rows;
    }

    // The sound of level 2 (played once) or level 3 (a loop): none, a built-in sound of the level's kind, a file in the sounds
    // folder, or a file to import into it. Choosing one plays it once. current: the sound chosen now. The list is read again when it opens, so that a file imported
    // in another row or added to the folder meanwhile shows without rebuilding the page.
    private ComboBox SoundCombo(NoticeLevel level, NoticeStyle style, Action<Action<NoticeStyle>> edit, string label, out Func<string> current, double width = 200)
    {
        var center = _app.Notices;
        var kind = NoticeSounds.KindOf(level) ?? NoticeSoundKind.Short;
        string chosen = NoticeSounds.Of(style.Sound, level);
        var choices = new List<(string Sound, string Label)>();
        var combo = new ComboBox { Width = width, Style = (Style)FindResource("SettingsCombo") };
        AutomationProperties.SetName(combo, label);
        current = () => chosen;
        bool filling = false;
        int Shown() => Math.Max(0, choices.FindIndex(choice => string.Equals(choice.Sound, chosen, StringComparison.OrdinalIgnoreCase)));
        void Show() { filling = true; combo.SelectedIndex = Shown(); filling = false; }
        void Fill()
        {
            var next = new List<(string Sound, string Label)> { (NoticeSounds.None, Loc.T("无", "None")) };
            next.AddRange(NoticeSounds.BuiltIn.Where(sound => sound.Kind == kind).Select(sound => (sound.Id, sound.Name)));
            // Only the files imported into this group: those of the other group are not offered.
            var files = NoticeSounds.Files(NoticeSounds.GroupFolder(center.SoundFolder, kind));
            next.AddRange(files.Select(file => (NoticeSounds.ForFile(kind, file), file)));
            // A chosen file that has left the folder stays listed, so that the row shows what is saved (the default plays meanwhile).
            if (NoticeSounds.Imported(chosen) is { } gone && !files.Contains(gone.Name, StringComparer.OrdinalIgnoreCase)) next.Add((chosen, gone.Name + Loc.T("（文件不存在）", " (missing)")));
            if (next.SequenceEqual(choices)) return;
            choices.Clear(); choices.AddRange(next);
            var labels = choices.Select(choice => choice.Label).ToList();
            labels.Add(Loc.T("导入文件…", "Import a file…"));
            filling = true; combo.ItemsSource = labels; filling = false;
            Show();
        }
        Fill();
        combo.DropDownOpened += (_, _) => Fill();
        combo.SelectionChanged += async (_, _) =>
        {
            int picked = combo.SelectedIndex;
            if (filling || picked < 0) return;
            if (picked < choices.Count)
            {
                string sound = choices[picked].Sound;
                if (string.Equals(sound, chosen, StringComparison.OrdinalIgnoreCase)) return;
                chosen = sound;
                center.Sounds.Once(sound);
                edit(s => s.Sound = sound);
                return;
            }
            // "Import a file…" is not a choice to keep: the row shows the saved sound again while the file is picked.
            Show();
            if (await ImportSoundAsync(center, kind) is not { } imported) return;
            chosen = imported;
            center.Sounds.Once(imported);
            edit(s => s.Sound = imported);
            Fill();
            Show();
        };
        return combo;
    }

    // Lets the user pick an audio file and copies it into the folder of the group the sound is for; the sound that names the
    // copy, or null when nothing was imported (the status line says why). A file that is in the group's folder already, or was
    // imported into the group before, is not copied again.
    private async Task<string?> ImportSoundAsync(NoticeCenter center, NoticeSoundKind group)
    {
        string kinds = string.Join(';', NoticeSounds.FileExtensions.Select(extension => "*" + extension));
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Loc.T("导入提示音", "Import a sound"), Filter = Loc.T("音频文件", "Audio files") + $" ({kinds})|{kinds}", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return null;
        string source = dialog.FileName, folder = NoticeSounds.GroupFolder(center.SoundFolder, group);
        try
        {
            long length = new FileInfo(source).Length;
            if (length > NoticeSounds.MaxFileBytes) { SaveStatus(Loc.T("文件超过 50 MB，无法导入。", "The file is larger than 50 MB and cannot be imported."), true); return null; }
            if (!NoticeSounds.FileExtensions.Contains(Path.GetExtension(source).ToLowerInvariant()) || !await NoticeSoundPlayer.PlayableAsync(source))
            {
                SaveStatus(Loc.T("无法播放这个文件。支持 WAV、MP3、M4A、AAC、FLAC、WMA。", "This file cannot be played. WAV, MP3, M4A, AAC, FLAC and WMA are supported."), true);
                return null;
            }
            SaveStatus("");
            string name = NoticeSounds.ImportName(source, []), target = Path.Combine(folder, name);
            bool inFolder = string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
            if (inFolder || File.Exists(target) && new FileInfo(target).Length == length) return NoticeSounds.ForFile(group, name);
            Directory.CreateDirectory(folder);
            name = NoticeSounds.ImportName(source, NoticeSounds.Files(folder));
            target = Path.Combine(folder, name);
            await Task.Run(() => File.Copy(source, target));
            return NoticeSounds.ForFile(group, name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveStatus(Loc.T("无法导入这个文件。", "The file could not be imported."), true);
            return null;
        }
    }

    // The sounds' volume and the folder of imported files. Which sound a level plays is chosen with the level's other looks.
    private System.Windows.Threading.DispatcherTimer? _soundTry;
    private void NoticeSoundSection(NoticeCenter center)
    {
        SectionTitle(Loc.T("提示音", "Sounds"), ActionButton(Loc.T("打开文件夹", "Open folder"), () => OpenFolder(center.SoundFolder)),
            () => Loc.T("闪动的提示音播放一次，常驻的提示音循环播放到提示消失。导入的文件按分组保存在这个文件夹的 flash、stay 中，删除文件即可移除。",
                "Flash's sound plays once; Stay's loops until the notice goes. Imported files are kept in this folder, in flash and stay by group; delete a file there to remove it."),
            description: Loc.T("提示音的音量。", "How loud notice sounds play."));
        // The volume is heard once the slider rests: the sound of level 2, or the default while that level has none.
        void Try()
        {
            if (_soundTry is null)
            {
                _soundTry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                _soundTry.Tick += (_, _) =>
                {
                    _soundTry.Stop();
                    center.Sounds.Once(NoticeSounds.Of(S.NoticeStyles.Flash.Sound, NoticeLevel.Glow) is { Length: > 0 } sound ? sound : NoticeSounds.DefaultShort);
                };
            }
            _soundTry.Stop(); _soundTry.Start();
        }
        Group(InlineSlider(Loc.T("音量", "Volume"), S.NoticeSoundVolume, 0, 100, 5, "%", value => { Change(s => s.NoticeSoundVolume = (int)Math.Round(value)); Try(); }));
    }

    private void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { SaveStatus(Loc.T("无法打开文件夹。", "The folder could not be opened."), true); }
    }

    // A row of segments whose group is named apart from its title: the same title (Effect) shows in several groups of one page.
    private FrameworkElement NoticeChoice<T>(string title, string group, T selected, (T Value, string Label)[] options, Action<T> change, double width, Func<string>? help = null) where T : notnull
        => Row(title, NoticeSegments(title, group, selected, options, change, width), help: help);

    private Border NoticeSegments<T>(string title, string group, T selected, (T Value, string Label)[] options, Action<T> change, double width) where T : notnull
    {
        var strip = new UniformGrid { Columns = options.Length, Width = width };
        foreach (var option in options)
        {
            var choice = new RadioButton { Style = (Style)FindResource("SettingsSegment"), Content = option.Label, GroupName = group, IsChecked = EqualityComparer<T>.Default.Equals(option.Value, selected) };
            AutomationProperties.SetName(choice, title + " " + option.Label); choice.Checked += (_, _) => change(option.Value); strip.Children.Add(choice);
        }
        return SegmentBorder(strip);
    }

    // The backlight: white (the island's own), five colors, or the application's color.
    private FrameworkElement LightRow(NoticeStyle style, Action<Action<NoticeStyle>> edit, string name)
    {
        string title = Loc.T("颜色", "Color"), appColor = Loc.T("跟随应用图标的颜色", "The app icon's color");
        return Row(title, LightSwatches(style, edit, name, title, appColor));
    }

    private StackPanel LightSwatches(NoticeStyle style, Action<Action<NoticeStyle>> edit, string name, string title, string appColor)
    {
        var swatches = new StackPanel { Orientation = Orientation.Horizontal };
        var choices = new List<(string Value, string Label)> { ("", Loc.T("白色", "White")) };
        choices.AddRange(NoticeStyle.Swatches.Select(color => (color, ColorWord(color))));
        choices.Add((NoticeStyle.AppColor, appColor));
        foreach (var (value, label) in choices)
        {
            var swatch = new RadioButton { Style = (Style)FindResource("SettingsClockSwatch"), GroupName = "NoticeLight" + name, IsChecked = style.Color == value, ToolTip = label,
                Margin = new Thickness(swatches.Children.Count == 0 ? 0 : 6, 0, 0, 0) };
            swatch.Background = value switch
            {
                "" => new SolidColorBrush(IslandNotice.DefaultLight),
                NoticeStyle.AppColor => AppColorBrush(),
                _ => UI.Brush(value)
            };
            AutomationProperties.SetName(swatch, title + " " + label);
            string chosen = value;
            swatch.Checked += (_, _) => edit(s => s.Color = chosen);
            swatches.Children.Add(swatch);
        }
        return swatches;
    }

    // The application's color, which differs from one application to the next: the swatches' blue, purple, red and amber across
    // the dot, corner to corner.
    private static LinearGradientBrush AppColorBrush()
    {
        string[] colors = [NoticeStyle.Swatches[0], NoticeStyle.Swatches[4], NoticeStyle.Swatches[3], NoticeStyle.Swatches[2]];
        double[] offsets = [.08, .36, .64, .92];
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        for (int i = 0; i < colors.Length; i++) brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(colors[i]), offsets[i]));
        brush.Freeze();
        return brush;
    }

    // The swatches' names, in NoticeStyle.Swatches' order.
    private static string ColorWord(string color) => Array.IndexOf(NoticeStyle.Swatches, color) switch
    {
        0 => Loc.T("蓝色", "Blue"), 1 => Loc.T("绿色", "Green"), 2 => Loc.T("琥珀色", "Amber"), 3 => Loc.T("红色", "Red"), _ => Loc.T("紫色", "Purple")
    };

    // When notices keep quiet: Windows' focus and presentation states, and DeckIsland's own pause.
    private void NoticeQuietSection(NoticeCenter center)
    {
        SectionTitle(Loc.T("免打扰", "Quiet times"), description: Loc.T("什么时候不提示通知。", "When notices stay silent."));
        static string PauseLabel(NoticeCenter center) => center.Paused ? Loc.T("恢复", "Resume") : Loc.T("暂停 1 小时", "Pause for 1 hour");
        var pause = ActionButton(PauseLabel(center), () => { center.Pause(center.Paused ? null : TimeSpan.FromHours(1)); ShowPage(NoticesSettingsPage); });
        // A pause that runs out while the page is open turns the button back as the status line changes.
        _noticeStatusLines.Add(() => pause.Content = PauseLabel(center));
        var pauseStatus = StatusLine(() => center.Paused && S.NoticesPausedUntil is { } until
            ? (Loc.T($"已暂停至 {until.ToLocalTime():HH:mm}，期间的通知只进入通知页", $"Paused until {until.ToLocalTime():HH:mm}; notices meanwhile only go to the notices page"), false) : ("", false));
        var focusStatus = StatusLine(() => center.SystemQuiet && !center.Paused ? (Loc.T("Windows 正处于专注、演示或锁定状态，提示暂不显示", "Windows is in focus, presentation or locked state; notices are held back"), false) : ("", false));
        string quiet = Loc.T("专注与演示时不打扰", "Quiet during focus and presentations");
        Group(Row(quiet, NoticeToggle(quiet, S.NoticeRespectFocus, value => Change(s => s.NoticeRespectFocus = value)),
                focusStatus, () => center.FocusSupported ? Loc.T("Windows 专注会话或演示模式期间不在岛上提示，结束后显示一次数量汇总。", "No notices show during a Windows focus session or presentation mode; afterwards one summary says how many arrived.")
                    : Loc.T("此 Windows 版本不提供专注会话接口，只识别演示模式。", "This version of Windows does not report focus sessions; only presentation mode is recognized.")),
            QuietRow(center, Loc.T("安静时段", "Quiet hours"), S.NoticeQuietHours, value => Change(s => s.NoticeQuietHours = value), QuietReason.Hours,
                () => Loc.T("来电、响铃的计时器和你在等的通知仍会提示。", "Calls, ringing timers and notices you are waiting for still show."), QuietHoursBoxes()),
            QuietRow(center, Loc.T("全屏应用时不打扰", "Quiet over full-screen apps"), S.NoticeQuietFullScreen, value => Change(s => s.NoticeQuietFullScreen = value), QuietReason.FullScreen,
                () => Loc.T("任一屏幕上有全屏应用时。", "While an app fills any screen.")),
            QuietRow(center, Loc.T("录屏或共享屏幕时不打扰", "Quiet while the screen is recorded or shared"), S.NoticeQuietCapture, value => Change(s => s.NoticeQuietCapture = value), QuietReason.Capture,
                () => Loc.T("有些应用共享屏幕的方式 Windows 不会报告。", "Some apps share the screen in ways Windows does not report.")),
            Row(Loc.T("暂停提醒", "Pause notices"), pause, pauseStatus));
    }

    private FrameworkElement QuietRow(NoticeCenter center, string name, bool on, Action<bool> set, QuietReason reason, Func<string> help, FrameworkElement? extra = null)
    {
        var status = StatusLine(() => center.QuietBy == reason ? (Loc.T("现在生效，提示暂不显示", "Active now; notices are held back"), false) : ("", false));
        var toggle = NoticeToggle(name, on, value => { set(value); center.UpdateQuiet(); });
        if (extra is null) return Row(name, toggle, status, help);
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(extra); controls.Children.Add(toggle);
        return Row(name, controls, status, help);
    }

    private FrameworkElement QuietHoursBoxes()
    {
        var boxes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
        boxes.Children.Add(Pick(S.NoticeQuietFrom, Loc.T("安静时段开始", "Quiet from"), value => Change(s => s.NoticeQuietFrom = value)));
        var dash = TextLine("–", 13, TextSecondary); dash.Margin = new Thickness(6, 0, 6, 0); dash.VerticalAlignment = VerticalAlignment.Center;
        boxes.Children.Add(dash);
        boxes.Children.Add(Pick(S.NoticeQuietTo, Loc.T("安静时段结束", "Quiet until"), value => Change(s => s.NoticeQuietTo = value)));
        return boxes;

        ComboBox Pick(int value, string name, Action<int> set)
        {
            var times = Enumerable.Range(0, 48).Select(i => 30 * i).ToList();
            if (!times.Contains(value)) times = [.. times.Append(value).Order()];
            var box = new ComboBox { Width = 84, Style = (Style)FindResource("SettingsCombo"), ItemsSource = times.Select(OffPeakPeriod.Format).ToList(),
                SelectedIndex = times.IndexOf(value), HorizontalContentAlignment = HorizontalAlignment.Center };
            box.DropDownOpened += (_, _) => box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => ShowChosen(box));
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) set(times[box.SelectedIndex]); };
            AutomationProperties.SetName(box, name); PopupMotion.Attach(box);
            return box;
        }
    }

    private CheckBox NoticeToggle(string name, bool value, Action<bool> changed, bool enabled = true)
    {
        var toggle = new CheckBox { Style = (Style)FindResource("SettingsToggle"), IsChecked = value, IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center,
            // No label beside it, so none of the room the style keeps for one; it lines up with the page's other switches.
            Padding = new Thickness(0) };
        AutomationProperties.SetName(toggle, name);
        toggle.Checked += (_, _) => changed(true); toggle.Unchecked += (_, _) => changed(false);
        return toggle;
    }

    // The history: how long it is kept ("退出时清空" keeps it in memory only), the clear button beside the title, and what went
    // wrong reading the saved file, with what can be done about it.
    private void NoticeHistorySection(NoticeCenter center)
    {
        var clear = ActionButton(Loc.T($"清空（{center.Hub.Notices.Count} 条）", $"Clear ({center.Hub.Notices.Count})"), () => { center.Clear(); ShowPage(NoticesSettingsPage); });
        AutomationProperties.SetName(clear, Loc.T("清空通知历史", "Clear notice history"));
        SectionTitle(Loc.T("通知历史", "Notice history"), clear, () => Loc.T("最多保留 500 条。", "At most 500 are kept."),
            description: Loc.T("过去的通知保留多久。", "How long past notices are kept."));
        int[] hours = [1, 24, 72, 168, 720];
        var labels = new List<string> { Loc.T("退出时清空", "Until exit") };
        labels.AddRange(hours.Select(h => h < 24 ? Loc.T($"{h} 小时", $"{h} h") : Loc.T($"{h / 24} 天", Loc.Count(h / 24, "day", "days"))));
        int index = !S.NoticeHistory ? 0 : Array.IndexOf(hours, S.NoticeHistoryHours) is var at && at >= 0 ? at + 1 : 2;
        var keep = new ComboBox { Width = 120, Style = (Style)FindResource("SettingsCombo"), ItemsSource = labels, SelectedIndex = index };
        AutomationProperties.SetName(keep, Loc.T("保留时间", "Keep for"));
        keep.SelectionChanged += (_, _) =>
        {
            int chosen = keep.SelectedIndex;
            if (chosen < 0) return;
            Change(s => { s.NoticeHistory = chosen > 0; if (chosen > 0) s.NoticeHistoryHours = hours[chosen - 1]; });
        };
        var rows = new List<FrameworkElement> { Row(Loc.T("保留时间", "Keep for"), keep) };
        Button Rebuild() => ActionButton(Loc.T("清空并重建", "Clear and start again"), () => { center.ResetHistory(); ShowPage(NoticesSettingsPage); });
        string Reason() => center.HistoryState == NoticeHistoryState.Refused && center.HistoryRefusal is { } refusal ? NoticeStorage.Describe(refusal, center.HistoryClosable) : NoticeHistory.Describe(center.HistoryState);
        if (center.HistoryState == NoticeHistoryState.Unreadable || center.HistoryState == NoticeHistoryState.Refused && center.HistoryRefusal is null)
            rows.Add(Row(Loc.T("无法读取已保存的通知", "Saved notices unreadable"), Rebuild(), TextLine(Reason(), 11, _palette.Negative)));
        else if (center.HistoryState is NoticeHistoryState.Unavailable or NoticeHistoryState.Refused or NoticeHistoryState.Denied)
        {
            // Follows a retry while the page shows.
            var reason = StatusLine(() => center.HistoryState is NoticeHistoryState.Unavailable or NoticeHistoryState.Refused or NoticeHistoryState.Denied
                ? (Reason(), true) : (Loc.T("已读取。", "Read."), false));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            void Add(Button button) { if (buttons.Children.Count > 0) button.Margin = new Thickness(8, 0, 0, 0); buttons.Children.Add(button); }
            string title;
            if (center.HistoryState == NoticeHistoryState.Refused)
            {
                title = Loc.T("无法使用保存通知的文件夹", "The notices folder cannot be used");
                if (center.HistoryRefusal == NoticeStorage.FolderTrust.Shared && center.HistoryClosable)
                    Add(ActionButton(Loc.T("仅限本人访问", "Make it mine only"), async () => { await center.CloseHistoryFolderAsync(); ShowPage(NoticesSettingsPage); }));
            }
            else
            {
                title = center.HistoryState == NoticeHistoryState.Denied ? Loc.T("没有权限读取已保存的通知", "Saved notices not readable") : Loc.T("暂时无法读取已保存的通知", "Saved notices not reachable");
                Add(ActionButton(Loc.T("重试", "Retry"), center.RetryHistory));
                if (center.HistoryState == NoticeHistoryState.Denied) Add(Rebuild());
            }
            rows.Add(Row(title, buttons, reason));
        }
        Group([.. rows]);
    }

    // The status lines follow the sources while the page is shown; the banner switches read Windows again whenever the settings
    // window comes forward, so one changed in Windows Settings meanwhile shows as it is.
    private void WatchNotices(NoticeCenter center)
    {
        var watcher = new Border();
        Action refresh = () => { foreach (var line in _noticeStatusLines.ToList()) line(); };
        EventHandler banners = (_, _) => { foreach (var read in _bannerSwitches.ToList()) read(); };
        watcher.Loaded += (_, _) => { center.Changed += refresh; Activated += banners; };
        watcher.Unloaded += (_, _) => { center.Changed -= refresh; Activated -= banners; };
        Target.Children.Add(watcher);
    }

    private TextBlock StatusLine(Func<(string Text, bool Problem)> read)
    {
        var line = TextLine("", 11.5, TextSecondary);
        line.TextWrapping = TextWrapping.Wrap; line.TextTrimming = TextTrimming.None; line.Margin = new Thickness(0, 2, 0, 0);
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        // An empty line takes no room, so a line whose state may come later can always be on the page.
        void Update() { var (text, problem) = read(); line.Text = text; line.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; line.Foreground = UI.Brush(problem ? _palette.Negative : TextSecondary); }
        Update();
        _noticeStatusLines.Add(Update);
        return line;
    }

    // Shown while Windows has not allowed DeckIsland to read notifications (or reading failed), with the way to change that.
    // DeckIsland also says when it runs without the package identity Windows needs before it can be asked at all.
    private FrameworkElement AccessRow(NoticeCenter center)
    {
        var allow = ActionButton(Loc.T("允许访问", "Allow access"), async () => { await center.RequestWindowsAccessAsync(); });
        var settings = ActionButton(Loc.T("打开系统设置", "Open Windows settings"), () => UI.OpenUrl("ms-settings:privacy-notifications"));
        settings.Margin = new Thickness(8, 0, 0, 0);
        var controls = new StackPanel { Orientation = Orientation.Horizontal }; controls.Children.Add(allow); controls.Children.Add(settings);
        var title = TextLine("", 13, _palette.Negative, FontWeights.SemiBold);
        var detail = StatusLine(() => _app.NotificationAccess switch
        {
            NotificationAccess.NeedsPackage => (Loc.T("读取 Windows 通知需要应用包标识：运行 scripts\\notifications\\register.ps1 注册后重启 DeckIsland。",
                "Reading Windows notifications needs a package identity: run scripts\\notifications\\register.ps1 as described in its header, then restart DeckIsland."), false),
            NotificationAccess.NeedsAccess => (Loc.T("允许后，DeckIsland 才能收到各个应用的通知。", "Once allowed, DeckIsland can receive apps' notifications."), false),
            NotificationAccess.Denied => (Loc.T("在“隐私和安全性 › 通知”中允许应用访问通知", "Allow apps to access notifications in Privacy & security › Notifications"), false),
            NotificationAccess.Unavailable => (Loc.T("稍后重试。", "Trying again shortly.") + (center.WindowsFailure.Length > 0 ? " " + center.WindowsFailure : ""), false),
            _ => ("", false)
        });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 12, 10) };
        labels.Children.Add(title); labels.Children.Add(detail);
        var row = new Grid { MinHeight = 44 };
        row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(labels); controls.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(controls, 1); row.Children.Add(controls);
        void Update()
        {
            var state = _app.NotificationAccess;
            title.Text = state switch
            {
                NotificationAccess.NeedsPackage => Loc.T("缺少应用包标识", "No package identity"),
                NotificationAccess.NeedsAccess => Loc.T("未获准读取 Windows 通知", "Not allowed to read Windows notifications"),
                NotificationAccess.Denied => Loc.T("Windows 拒绝了读取通知", "Windows denies reading notifications"),
                NotificationAccess.Unavailable => Loc.T("读取 Windows 通知失败", "Reading Windows notifications failed"),
                _ => ""
            };
            allow.Visibility = state == NotificationAccess.NeedsAccess ? Visibility.Visible : Visibility.Collapsed;
            settings.Visibility = state == NotificationAccess.Denied ? Visibility.Visible : Visibility.Collapsed;
            row.Visibility = title.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Update(); _noticeStatusLines.Add(Update);
        return row;
    }
}
