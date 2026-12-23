using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

// "系统监控 › 增强传感器": the processor's temperature and power read through the PawnIO driver (Native.SensorSetup). Two steps,
// each with its state: PawnIO, which the user installs (winget in a window of its own, or PawnIO's own download), and the sensor
// service, set up and removed with one administrator prompt each. The states are looked at again whenever the page is shown or the
// window comes back to the front, so returning from PawnIO's installer shows it installed. Without either, the monitor still reads
// what Windows gives and a hardware monitor the user runs (MonitorBridges); one line says so.
public sealed partial class SettingsWindow
{
    internal const int SensorsPage = 10;
    private Action? _refreshSensors;
    private bool _sensorsBusy;
    private string? _sensorsFailure;
    private int _sensorsGeneration;

    private void SensorsSettings()
    {
        // Each step: a box in its state's color with the state, a line only for the version or a hint, and the button that changes it.
        var pawnIo = new StepState(this, "PawnIO");
        var service = new StepState(this, Loc.T("传感器服务", "Sensor service"));
        // What is read now, a tile per reading, or why nothing is.
        var readings = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -TileGap, 0), Tag = NoDivider };
        SectionTitle(Loc.T("第一步：PawnIO 驱动", "Step 1: PawnIO driver"), description: Loc.T("读取处理器所需的驱动。", "The driver that reads the processor."));
        Group(pawnIo.Root);
        SectionTitle(Loc.T("第二步：传感器服务", "Step 2: Sensor service"), description: Loc.T("通过驱动读取温度和功耗的服务。", "The service that reads temperature and power through the driver."));
        Group(readings, service.Root);
        PageNote(Loc.T("未启用时，也会读取正在运行的 HWiNFO（需打开共享内存）或 LibreHardwareMonitor（需打开远程网页服务）。",
            "Until then, a running HWiNFO (with shared memory on) or LibreHardwareMonitor (with its remote web server on) is read too."));

        void Fill()
        {
            int generation = ++_sensorsGeneration;
            var state = Native.SensorSetup.State;
            string? version = Native.SensorSetup.PawnIoVersion;
            if (version is null)
            {
                var install = ActionButton(Loc.T("安装", "Install"), InstallPawnIo, primary: true);
                AutomationProperties.SetName(install, Loc.T("安装 PawnIO", "Install PawnIO"));
                pawnIo.Show(Step.Off, Loc.T("未安装", "Not installed"), install);
            }
            else
            {
                var remove = ActionButton(Loc.T("卸载", "Uninstall"), UninstallPawnIo); remove.Style = (Style)FindResource("SettingsOutlineButton");
                AutomationProperties.SetName(remove, Loc.T("卸载 PawnIO", "Uninstall PawnIO"));
                remove.IsEnabled = !_sensorsBusy;
                pawnIo.Show(Step.Done, Loc.T("已安装", "Installed"), remove,
                    version.Length > 0 ? Loc.T("版本 ", "Version ") + version : null);
            }

            bool installed = Native.SensorSetup.ServiceInstalled;
            Button action;
            if (installed)
            {
                action = ActionButton(Loc.T("停用", "Turn off"), DisableSensors); action.Style = (Style)FindResource("SettingsOutlineButton");
                AutomationProperties.SetName(action, Loc.T("停用传感器服务", "Turn off the sensor service"));
            }
            else
            {
                action = ActionButton(Loc.T("启用", "Turn on"), EnableSensors, primary: true);
                AutomationProperties.SetName(action, Loc.T("启用传感器服务", "Turn on the sensor service"));
            }
            action.IsEnabled = !_sensorsBusy && (installed || state != Native.SensorSetupState.NoPawnIo);
            if (_sensorsBusy) service.Show(Step.Off, Loc.T("正在处理…", "Working…"), action);
            else if (_sensorsFailure is { } failure)
                service.Show(installed ? Step.Done : Step.Off, installed ? Loc.T("已启用", "On") : Loc.T("未启用", "Off"), action, failure, Step.Failed);
            else if (installed && state == Native.SensorSetupState.NoPawnIo)
                service.Show(Step.Caution, Loc.T("无法读数", "Not reading"), action, Loc.T("PawnIO 未安装", "PawnIO is not installed"), Step.Caution);
            else if (installed) service.Show(Step.Done, Loc.T("已启用", "On"), action, Loc.T("在后台运行。", "Running in the background."));
            else if (state == Native.SensorSetupState.NoPawnIo)
                service.Show(Step.Off, Loc.T("未启用", "Off"), action, Loc.T("需要先安装 PawnIO", "Install PawnIO first"));
            else service.Show(Step.Off, Loc.T("未启用", "Off"), action);

            readings.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
            if (installed)
            {
                readings.Children.Clear();
                readings.Children.Add(ReadingTile(Loc.T("当前读数", "Reading now"), Loc.T("读取中…", "Reading…"), TextSecondary, 14));
                // The service is started and asked off the window's thread; a newer fill drops an older answer.
                _ = Task.Run(Native.SensorClient.ReadOnce).ContinueWith(task =>
                {
                    if (generation != _sensorsGeneration || !IsLoaded) return;
                    var (parts, problem) = Readings(task.IsCompletedSuccessfully ? task.Result : null);
                    readings.Children.Clear();
                    if (problem is not null) readings.Children.Add(ReadingTile(Loc.T("当前读数", "Reading now"), problem, _palette.Negative, 14));
                    foreach (var (label, value, hot) in parts) readings.Children.Add(ReadingTile(label, value, hot ? CautionColor : TextPrimary, 20));
                }, TaskScheduler.FromCurrentSynchronizationContext());
            }
        }
        Fill();
        _refreshSensors = Fill;
    }

    private enum Step { Off, Done, Caution, Failed }

    private Border ReadingTile(string label, string value, string color, double size)
    {
        var text = TextLine(value, size, color, FontWeights.Bold); text.TextWrapping = TextWrapping.Wrap; text.Margin = new Thickness(0, 6, 0, 0);
        return new Border
        {
            Child = new StackPanel { Children = { TextLine(label, 12, TextSecondary), text } }, Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, TileGap, TileGap), CornerRadius = new CornerRadius(10),
            Background = UI.Brush(_palette.Tile), BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(1)
        };
    }

    // A step's box, built again for each state.
    private sealed class StepState(SettingsWindow owner, string name)
    {
        public Border Root { get; } = new() { Tag = NoDivider };

        public void Show(Step step, string word, Button button, string? detail = null, Step detailTone = Step.Off)
        {
            button.VerticalAlignment = VerticalAlignment.Center;
            Root.Child = owner.StatusBox((detailTone == Step.Off ? step : detailTone) switch
            {
                Step.Done => BoxTone.Good,
                Step.Caution => BoxTone.Caution,
                Step.Failed => BoxTone.Problem,
                _ => BoxTone.Neutral
            }, name + " · " + word, detail ?? "", button);
        }
    }

    // A link inside a line of text: the accent color, underlined under the pointer or with keyboard focus.
    private Hyperlink InlineLink(string text, string url)
    {
        var link = new Hyperlink(new Run(text)) { Foreground = UI.Brush(_palette.Link), TextDecorations = null, ToolTip = url, Cursor = System.Windows.Input.Cursors.Hand };
        void Underline() => link.TextDecorations = link.IsMouseOver || link.IsKeyboardFocused ? TextDecorations.Underline : null;
        link.MouseEnter += (_, _) => Underline(); link.MouseLeave += (_, _) => Underline();
        link.GotKeyboardFocus += (_, _) => Underline(); link.LostKeyboardFocus += (_, _) => Underline();
        link.Click += (_, _) => UI.OpenUrl(url);
        AutomationProperties.SetName(link, text.TrimEnd(' ', '↗'));
        return link;
    }

    // A processor at or above this is running hot, and its reading takes the caution color.
    private const double HotCelsius = 80;

    // What the service reads now, or why it reads nothing.
    private static (List<(string Label, string Value, bool Hot)> Parts, string? Problem) Readings(SensorReport? report)
    {
        (List<(string, string, bool)>, string?) None(string why) => ([], why);
        if (report is null) return None(Loc.T("服务没有响应", "The service did not answer"));
        if (report.Version < SensorReport.CurrentVersion) return None(Loc.T("服务版本较旧，请停用后重新启用", "The service is out of date: turn it off and on again"));
        var parts = new List<(string, string, bool)>();
        if (report.Package is { } celsius) parts.Add((Loc.T("当前读数 · CPU", "Reading now · CPU"), Temperatures.Detail(celsius), celsius >= HotCelsius));
        if (report.PackageWatts is { } watts) parts.Add((Loc.T("功耗", "Power"), PowerFormat.Watts(watts) + " W", false));
        if (report.Cores.Count > 0)
            parts.Add((report.CoresAreCcds ? "CCD" : Loc.T("核心", "Cores"), Temperatures.Format(report.Cores.Min()) + "–" + Temperatures.Format(report.Cores.Max()) + " " + Temperatures.Unit, false));
        return report.Status switch
        {
            SensorStatus.NoDriver => None(Loc.T("PawnIO 驱动未运行", "The PawnIO driver is not running")),
            SensorStatus.NoModule => None(Loc.T("缺少 PawnIO 模块，请停用后重新启用", "PawnIO's modules are missing: turn it off and on again")),
            SensorStatus.Unsupported => None(Loc.T("不支持此处理器", "This processor is not supported")),
            SensorStatus.Failed => None(Loc.T("读取失败", "Could not read")),
            _ => parts.Count > 0 ? (parts, null) : None(Loc.T("处理器没有给出读数", "The processor gave no reading"))
        };
    }

    private void InstallPawnIo()
    {
        if (!Native.SensorSetup.RunWinget(true)) UI.OpenUrl(Native.SensorSetup.PawnIoDownload);
    }

    private void UninstallPawnIo()
    {
        if (!Confirm(Loc.T("卸载 PawnIO", "Uninstall PawnIO"),
            Loc.T("FanControl、LibreHardwareMonitor 等软件也可能使用这个驱动，卸载后它们也会受影响。", "Other software such as FanControl or LibreHardwareMonitor may use this driver too, and will be affected."),
            Loc.T("卸载", "Uninstall"))) return;
        if (!Native.SensorSetup.RunWinget(false)) UI.OpenUrl("ms-settings:appsfeatures");
    }

    private void EnableSensors() => _ = RunSensorSetupAsync(Native.SensorSetup.EnableAsync);

    private void DisableSensors()
    {
        if (Confirm(Loc.T("停用传感器服务", "Turn off the sensor service"),
            Loc.T("会删除传感器服务及其文件，Windows 会请求管理员确认。PawnIO 驱动不受影响。", "Removes the sensor service and its files; Windows asks an administrator to confirm. PawnIO is left as it is."),
            Loc.T("停用", "Turn off")))
            _ = RunSensorSetupAsync(Native.SensorSetup.DisableAsync);
    }

    private async Task RunSensorSetupAsync(Func<CancellationToken, Task> step)
    {
        if (_sensorsBusy) return;
        _sensorsBusy = true; _sensorsFailure = null; _refreshSensors?.Invoke();
        try { await step(CancellationToken.None); }
        catch (OperationCanceledException) { _sensorsFailure = Loc.T("操作超时", "Timed out"); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.IO.IOException or UnauthorizedAccessException)
        { _sensorsFailure = ex.Message; }
        finally { _sensorsBusy = false; if (IsLoaded) _refreshSensors?.Invoke(); }
    }
}
