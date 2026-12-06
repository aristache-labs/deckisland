using DeckIsland;
using DeckIsland.Core;

namespace ReadmeMedia;

// The review scene's readouts (HUDs): every kind the collapsed dock shows, built as the app builds them (App.Hud.cs, App.HudMore.cs,
// App.Calls.cs, App.InputMethods.cs, App.DockAutomations.cs), with invented devices and names. Steps of one readout share its key, so
// they move it in place (a volume key held down).
internal sealed partial class Renderer
{
    private sealed record HudSample(string Name, string En, string Zh, HudMessage[] Steps);

    private static readonly TimeSpan Stay = TimeSpan.Zero;

    private static IEnumerable<HudSample> HudSamples()
    {
        HudMessage[] Levels(string key, HudIcon icon, string label, double from, double to) =>
            [.. Enumerable.Range(0, 6).Select(i => from + (to - from) * i / 5).Select(level =>
                new HudMessage(key, icon, "", level, Lit: true, Label: $"{label} {Math.Round(level * 100)}%", Hold: Stay))];

        yield return new("volume", "Volume", "音量", Levels("volume", HudIcon.Volume, "Volume", .3, .7));
        yield return new("muted", "Muted", "静音", [new("volume", HudIcon.Muted, "", 0, Label: "Muted", Hold: Stay)]);
        yield return new("brightness", "Brightness", "亮度", Levels("brightness", HudIcon.Brightness, "Brightness", .5, .85));
        yield return new("charging", "Charging", "正在充电",
            [new("battery", HudIcon.Charging, "Charging", Figure: "64%", Lit: true, IconLevel: .64, FigureColor: "#30D158", Hold: Stay)]);
        yield return new("low-battery", "Low battery", "电量不足",
            [new("battery", HudIcon.Battery, "Low battery", Figure: "15%", IconLevel: .15, Hold: Stay)]);
        yield return new("power-mode", "Power mode", "电源模式", [new("power", HudIcon.PowerMode, "Best performance", Lit: true, Hold: Stay)]);
        yield return new("energy-saver", "Energy saver", "节能模式",
            [new("power", HudIcon.PowerMode, "Energy saver on", On: true, Lit: true, Reserve: "Energy saver off", Hold: Stay)]);
        yield return new("caps-lock", "Caps Lock", "大写锁定",
            [new("lock:caps", HudIcon.Lock, "Caps Lock on", On: true, Lit: true, Reserve: "Caps Lock off", Hold: Stay)]);
        yield return new("num-lock", "Num Lock", "数字锁定",
            [new("lock:num", HudIcon.NumLock, "Num Lock off", On: false, Reserve: "Num Lock off", Hold: Stay)]);
        yield return new("insert", "Insert", "插入模式", [new("insert", HudIcon.Insert, "Insert on", On: true, Lit: true, Reserve: "Insert off", Hold: Stay)]);
        yield return new("input-method", "Input method", "输入法",
            [new("input-method", HudIcon.Insert, "English (US)", Label: "Input method", Hold: Stay)]);
        yield return new("bluetooth", "Bluetooth", "蓝牙",
            [new("bluetooth-radio", HudIcon.Bluetooth, "Bluetooth on", On: true, Lit: true, Reserve: "Bluetooth off", Hold: Stay)]);
        yield return new("headphones", "Headphones connected", "耳机已连接",
            [new("bluetooth:Studio Buds", HudIcon.Headphones, "Studio Buds · Connected", Figure: "80%", Lit: true, Hold: Stay)]);
        yield return new("output", "Sound output", "声音输出", [new("output", HudIcon.Speaker, "Desk Speakers", Lit: true, Hold: Stay)]);
        yield return new("microphone", "Microphone", "麦克风", [new("mic", HudIcon.MicOff, "Microphone muted", Hold: Stay)]);
        yield return new("call", "Call", "通话",
            [new("call", HudIcon.Mic, "12:48", Figure: "live", FigureColor: "#30D158", Lit: true, Hold: Stay)]);
        yield return new("download", "Download", "下载",
        [
            new("download", HudIcon.Download, "release-notes.pdf", Figure: "8.4 MB/s", Lit: true, Hold: Stay),
            new("download", HudIcon.Done, "release-notes.pdf", Figure: "Completed", Lit: true, Hold: Stay)
        ]);
        yield return new("copied", "Copied", "已复制", [new("copy", HudIcon.Copy, "Copied", Figure: "Text", Lit: true, Hold: Stay)]);
        yield return new("network", "Network", "网络", [new("network", HudIcon.Network, "Back online", Figure: "Studio Wi-Fi", Lit: true, Hold: Stay)]);
        yield return new("airplane", "Airplane mode", "飞行模式",
            [new("airplane", HudIcon.Airplane, "Airplane mode on", On: true, Lit: true, Reserve: "Airplane mode off", Hold: Stay)]);
        yield return new("display", "Display", "显示器", [new("monitor:review", HudIcon.Display, "External display", Figure: "144 Hz", Lit: true, Hold: Stay)]);
        yield return new("do-not-disturb", "Do not disturb", "勿扰模式",
            [new("dnd", HudIcon.DoNotDisturb, "Do not disturb on", On: true, Lit: true, Reserve: "Do not disturb off", Hold: Stay)]);
        yield return new("quota-reset", "Quota reset", "额度重置",
            [new("reset:review", HudIcon.Done, "Codex · Weekly reset", Figure: "100% left", Lit: true, FigureColor: "#30D158", Hold: Stay)]);
        yield return new("notice", "Dock notice", "灵动岛通知",
            [new("automation:review", HudIcon.Notice, "Build finished", Body: "deckisland · all checks passed", Hold: Stay)]);
    }

    private void ShowHud(HudMessage message) => Program.Call(_deck, "ShowHudInline", [typeof(HudMessage)], message);
    private void EndHud() => Program.Call(_deck, "EndHud", []);
}
