using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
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
        var state = !helper.Exists ? Loc.T("未安装", "Not installed")
            : helper.State == HelperServiceState.Running ? Loc.T("已安装，正在运行", "Installed · Running")
            : Loc.T("已安装，待命", "Installed · On standby");
        if (helper.Exists && !helper.CurrentUserAllowed)
            state += " · " + Loc.T("当前用户没有使用权限", "This user is not allowed to read it");

        CostHeading(Loc.T("流量统计", "Traffic measurement"));
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 2,7 H 14 M 2,7 L 5,4 M 2,7 L 5,10 M 14,10 H 2 M 14,10 L 11,7 M 14,10 L 11,13",
            Loc.T("统计智能体流量", "Measure agent traffic"), Loc.T("仅记录智能体网络字节数，不读取内容或目的地。", "Record agent network bytes on this computer without reading contents or destinations."),
            Toggle(S.SpeedTraffic, Loc.T("统计智能体流量", "Measure agent traffic"), value => { Change(s => s.SpeedTraffic = value); ShowPage(AgentSpeedTrafficPage); }))));
        var tools = Toggle(S.SpeedTrafficIncludeTools, Loc.T("包括工具流量", "Include tool traffic"),
            value => Change(s => s.SpeedTrafficIncludeTools = value));
        tools.IsEnabled = S.SpeedTraffic;
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 2,11 L 7,6 A 4,4 0 0 1 11,2 L 9,5 L 11,7 L 14,5 A 4,4 0 0 1 10,10 L 5,15 Z",
            Loc.T("包括智能体运行的工具", "Include tools the agents run"),
            Loc.T("显示 npm、git 等工具的流量。历史分别记录智能体和工具。", "Include activity from tools such as npm and git. History stores agent and tool traffic separately."), tools)));
        var units = SegmentBorder(DockChoices("AgentTrafficUnit", [(Loc.T("字节/秒", "Bytes/s"), false), (Loc.T("比特/秒", "Bits/s"), true)],
            S.SpeedTrafficBits, value => Change(s => s.SpeedTrafficBits = value)));
        units.IsEnabled = S.SpeedTraffic;
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 2,12 A 6,6 0 1 1 14,12 M 8,12 L 12,5",
            Loc.T("速度单位", "Speed unit"), Loc.T("用于智能体的实时流量。", "Applies to live agent traffic."), units), 16));

        CostHeading(Loc.T("智能体流量", "Per-Agent Traffic"));
        var install = AgentSpeedButton(helper.IsInstalledForCurrentUser ? Loc.T("更新助手…", "Update helper…") : Loc.T("安装助手…", "Install helper…"), () => RunTrafficHelper(install: true));
        var remove = AgentSpeedButton(Loc.T("移除助手…", "Remove helper…"), () =>
        {
            if (Confirm(Loc.T("移除流量助手", "Remove Traffic Helper"),
                Loc.T("移除后，DeckIsland 将不能统计各智能体的网络流量。", "Removing the helper stops per-agent traffic measurement."),
                Loc.T("移除", "Remove"))) RunTrafficHelper(install: false);
        });
        install.IsEnabled = Native.TrafficHelperSetup.Available && !_trafficBusy;
        remove.IsEnabled = Native.TrafficHelperSetup.Available && !_trafficBusy;
        var actions = new StackPanel { Children = { install } };
        if (helper.Exists) { remove.Margin = new Thickness(0, 6, 0, 0); actions.Children.Add(remove); }
        var note = Native.TrafficHelperSetup.Available
            ? Loc.T("助手以受限 Windows 服务运行，只计算每个程序的字节数。安装或移除时 Windows 会请求管理员授权。",
                "A restricted Windows service counts bytes per program. Windows asks for administrator approval when you install or remove it.")
            : Loc.T("此版本没有包含流量助手。", "This build does not include the traffic helper.");
        var details = CostLink(Loc.T("助手有什么作用？", "What does it do?"), "https://github.com/zoefix/agent-speed/blob/main/spec/WINDOWS-SERVICE.md");
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 8,1 L 14,4 V 8 Q 14,12 8,15 Q 2,12 2,8 V 4 Z M 5,8 L 7,10 L 11,6",
            Loc.T("流量助手", "Traffic Helper"), state + "\n" + note + (_trafficStatus is { } status ? "\n" + status : ""), actions, details)));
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
        if (IsLoaded && _page == AgentSpeedTrafficPage) ShowPage(AgentSpeedTrafficPage);
    }
}
