using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using AgentSpeed.Core.Traffic;
using DeckIsland.Core;
using AgentSpeed.Core.Traffic.Windows;

namespace DeckIsland;

// "网络流量" (AgentSpeedTrafficPage), under Agent speed: whether the traffic of the agents is measured, and the helper service that makes
// the per-process figures possible. The machine's own totals need no helper.
public sealed partial class SettingsWindow
{
    internal const int AgentSpeedTrafficPage = 42;
    private string? _trafficStatus;
    private bool _trafficBusy;

    private void AgentSpeedTrafficSettings()
    {
        var helper = Native.TrafficHelperSetup.State();
        var snapshot = _app.SpeedTrafficSnapshot;
        var state = !helper.Exists ? Loc.T("未安装", "Not installed")
            : helper.State == HelperServiceState.Running ? Loc.T("已安装，正在运行", "Installed and running")
            : Loc.T("已安装，未运行", "Installed, not running");
        if (helper.Exists && !helper.CurrentUserAllowed) state += " · " + Loc.T("当前用户没有使用权限", "this user is not allowed to read it");
        var live = snapshot.MachineLive is { } rate ? Loc.T("本机现在：", "This PC now: ") + "↓ " + TrafficFormat.Rate(rate.Rx) + "  ↑ " + TrafficFormat.Rate(rate.Tx) : "";
        Target.Children.Add(OptionsCard(Loc.T("网络流量", "Network traffic"), Loc.T("统计这台电脑和各个智能体的网络字节数，不读取内容。", "Counts the network bytes of this PC and of each agent. No content is read."),
            SwitchRow(Loc.T("统计网络流量", "Measure network traffic"), Loc.T("本机总量用 Windows 计数器读取，不需要任何额外组件。", "The totals of this PC come from the Windows counters and need nothing extra.") + (live.Length > 0 ? "\n" + live : ""),
                S.SpeedTraffic, value => { Change(s => s.SpeedTraffic = value); _app.EnsureSpeedTraffic(); ShowPage(AgentSpeedTrafficPage); })));

        var install = ActionButton(helper.IsInstalledForCurrentUser ? Loc.T("更新助手…", "Update helper…") : Loc.T("安装助手…", "Install helper…"), () => RunTrafficHelper(install: true));
        var remove = ActionButton(Loc.T("移除助手…", "Remove helper…"), () => RunTrafficHelper(install: false));
        install.IsEnabled = Native.TrafficHelperSetup.Available && !_trafficBusy; remove.IsEnabled = Native.TrafficHelperSetup.Available && helper.Exists && !_trafficBusy;
        remove.Margin = new Thickness(8, 0, 0, 0);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8), Children = { install, remove } };
        var note = Native.TrafficHelperSetup.Available
            ? Loc.T("每个智能体各自的流量需要一个很小的 Windows 服务（流量助手），它以受限账户运行，只计字节。安装和移除各弹出一次系统授权提示，只有你点击按钮才会发生。",
                "The traffic of each agent needs a small Windows service (the traffic helper). It runs as a restricted account and only counts bytes. Installing and removing each show one system prompt, and happen only when you click.")
            : Loc.T("这个版本没有带流量助手，所以无法安装；本机总量仍然可用。", "This build does not include the traffic helper, so it cannot be installed; the totals of this PC still work.");
        var status = TextLine(_trafficStatus ?? "", 12, TextSecondary);
        status.TextWrapping = TextWrapping.Wrap;
        var noteText = TextLine(note, 12, TextSecondary); noteText.TextWrapping = TextWrapping.Wrap;
        Target.Children.Add(OptionsCard(Loc.T("流量助手", "Traffic helper"), Loc.T("状态：", "State: ") + state, new StackPanel { Children = { noteText, actions, status } }));
    }

    private async void RunTrafficHelper(bool install)
    {
        _trafficBusy = true; _trafficStatus = Loc.T("请在系统授权提示中确认…", "Confirm in the system prompt…"); ShowPage(AgentSpeedTrafficPage);
        try
        {
            var owner = new WindowInteropHelper(this).Handle;
            var result = await (install ? Native.TrafficHelperSetup.InstallAsync(owner) : Native.TrafficHelperSetup.RemoveAsync(owner));
            _trafficStatus = result.Outcome switch
            {
                HelperInstallOutcome.Done => install ? Loc.T("已安装并启动。", "Installed and started.") : Loc.T("已移除。", "Removed."),
                HelperInstallOutcome.Cancelled => Loc.T("已取消，没有任何改动。", "Cancelled; nothing changed."),
                HelperInstallOutcome.Refused => Loc.T("助手拒绝执行（校验失败）：", "The helper refused: ") + result.Message,
                _ => Loc.T("没有成功：", "It did not work: ") + result.Message
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException) { _trafficStatus = ex.Message; }
        finally { _trafficBusy = false; }
        ShowPage(AgentSpeedTrafficPage);
    }
}
