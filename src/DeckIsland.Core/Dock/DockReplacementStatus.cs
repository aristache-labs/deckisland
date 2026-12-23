namespace DeckIsland.Core;

public enum DockNetKind { None, Wired, Wireless }
public enum DockNetGlyph { Wired, Offline, WifiOff, WifiUnlinked, Wifi0, Wifi1, Wifi2, Wifi3 }
public enum DockSoundGlyph { Muted, Low, Mid, High }
public enum DockBatteryTone { Normal, Charging, Saver, Low }
// Crest's eight, then Windows' own quick settings Crest leaves out (asked for beyond Crest).
public enum DockQuickChip { Saver, Airplane, Ethernet, Mic, Cast, Night, Dnd, Access, Hotspot, Captions, Nearby, Project }

/// <summary>The connection in use: its kind, whether a Wi-Fi radio is on (null: none), its signal 0..5 and its name, Wi-Fi only.</summary>
public sealed record DockNetState(DockNetKind Kind, bool? Wifi, int? Bars, string? Ssid);
/// <summary>The default output's volume, 0..100.</summary>
public sealed record DockSoundState(int Level, bool Muted);
/// <summary>The machine's power: a battery or not, its charge (null unknown), charging, on mains, Energy saver.</summary>
public sealed record DockPowerState(bool Battery, int? Percent, bool Charging, bool Ac, bool Saver);
/// <summary>What the status item draws; null where nothing is known.</summary>
public sealed record DockStatusState(DockPowerState? Power, DockNetState? Network, DockSoundState? Sound,
    (bool Mic, bool Camera, bool Location) Privacy = default);

// The rules of the bar's status item and its Quick Settings panel (Step 20), after Crest's statusModel.ts and panelModel.ts, with its
// test values. Pure.
public static class DockReplacementStatus
{
    /// <summary>A signal (0..5, null unknown) as the fan's level: four bars or more, or none known, light the whole fan.</summary>
    public static DockNetGlyph BarsGlyph(int? bars) => bars is null or >= 4 ? DockNetGlyph.Wifi3 : bars >= 3 ? DockNetGlyph.Wifi2 : bars >= 1 ? DockNetGlyph.Wifi1 : DockNetGlyph.Wifi0;

    public static DockNetGlyph NetGlyph(DockNetState n) => n.Kind switch
    {
        DockNetKind.Wired => DockNetGlyph.Wired,
        DockNetKind.Wireless => BarsGlyph(n.Bars),
        _ => n.Wifi is null ? DockNetGlyph.Offline : n.Wifi == true ? DockNetGlyph.WifiUnlinked : DockNetGlyph.WifiOff,
    };

    /// <summary>The bars the Cells style lights for a network glyph, of four.</summary>
    public static int WifiBars(DockNetGlyph g) => g switch { DockNetGlyph.Wifi0 => 1, DockNetGlyph.Wifi1 => 2, DockNetGlyph.Wifi2 => 3, DockNetGlyph.Wifi3 => 4, _ => 0 };

    /// <summary>The Wi-Fi tile's line: the SSID when known, else On / Connected / Not connected / Off. Beside a cable it says only On or Off.</summary>
    public static (string En, string Zh, string? Ssid) WifiTile(bool on, DockNetState? n)
    {
        if (!on) return ("Off", "关闭", null);
        if (n?.Kind == DockNetKind.Wireless) return ("Connected", "已连接", n.Ssid);
        return n?.Kind == DockNetKind.Wired ? ("On", "开启", null) : ("Not connected", "未连接", null);
    }

    public static DockSoundGlyph? SoundGlyph(DockSoundState? s) =>
        s is null ? null : s.Muted || s.Level == 0 ? DockSoundGlyph.Muted : s.Level < 34 ? DockSoundGlyph.Low : s.Level < 67 ? DockSoundGlyph.Mid : DockSoundGlyph.High;

    /// <summary>The battery's colour, null without one: green on mains (a charge limit pauses the charging of a full enough battery), red at
    /// 20 % and under, where the Battery widget turns red, yellow in Energy saver.</summary>
    public static DockBatteryTone? BatteryTone(DockPowerState? p) => p is not { Battery: true } ? null
        : p.Charging || p.Ac ? DockBatteryTone.Charging : p.Percent <= 20 ? DockBatteryTone.Low : p.Saver ? DockBatteryTone.Saver : DockBatteryTone.Normal;

    /// <summary>The icon font's battery for a charge in tenths; the font keeps its last ones apart from the row of the others.</summary>
    public static char BatteryIcon(int? percent, bool charging)
    {
        int tenths = (int)Math.Round(Math.Clamp(percent ?? 100, 0, 100) / 10.0);
        return charging ? tenths switch { 10 => '\uEA93', 9 => '\uE83E', _ => (char)(0xE85A + tenths) } : tenths == 10 ? '\uE83F' : (char)(0xE850 + tenths);
    }

    /// <summary>The battery's width over its height in each style.</summary>
    public static double BatteryRatio(DockStatusStyle style) => style switch { DockStatusStyle.Icons => 1, DockStatusStyle.Windows => 27 / 16.0, _ => 26 / 16.0 };

    /// <summary>What an app uses now, in the order the status item draws it.</summary>
    public static List<string> PrivacyWords(DockStatusState s, Func<string, string, string> t)
    {
        var parts = new List<string>();
        if (s.Privacy.Location) parts.Add(t("位置正在使用", "Location in use"));
        if (s.Privacy.Mic) parts.Add(t("麦克风正在使用", "Microphone in use"));
        if (s.Privacy.Camera) parts.Add(t("摄像头正在使用", "Camera in use"));
        return parts;
    }

    /// <summary>The status item's spoken name: what apps use now, network, volume, battery (only with a level).</summary>
    public static string Name(DockStatusState s, Func<string, string, string> t)
    {
        var parts = PrivacyWords(s, t);
        if (s.Network is { } n)
            parts.Add(n.Kind switch
            {
                DockNetKind.Wireless => n.Ssid is { } ssid ? t($"WLAN：{ssid}", $"Wi-Fi: {ssid}") : t("WLAN", "Wi-Fi"),
                DockNetKind.Wired => t("以太网", "Ethernet"),
                _ => n.Wifi is null ? t("无连接", "No connection") : n.Wifi == true ? t("未连接", "Not connected") : t("WLAN 已关闭", "Wi-Fi off"),
            });
        if (s.Sound is { } snd) parts.Add(SoundGlyph(snd) == DockSoundGlyph.Muted ? t("已静音", "Muted") : t($"音量 {snd.Level}%", $"Volume {snd.Level}%"));
        if (s.Power is { Battery: true, Percent: { } p } power) parts.Add(power.Charging ? t($"电池 {p}%，正在充电", $"Battery {p}%, charging")
            : power.Ac ? t($"电池 {p}%，已接通电源", $"Battery {p}%, plugged in") : power.Saver ? t($"电池 {p}%，节能模式", $"Battery {p}%, Energy saver") : t($"电池 {p}%", $"Battery {p}%"));
        return parts.Count > 0 ? string.Join(", ", parts) : t("状态", "Status");
    }

    /// <summary>The pill for a bar `height` tall: 70 % of it on an even number of px, a third of its own height on each side.</summary>
    public static (int Height, int Pad) Pill(double height)
    {
        int h = 2 * (int)Math.Round(height * 0.35, MidpointRounding.AwayFromZero);
        return (h, (int)Math.Round(h / 3.0, MidpointRounding.AwayFromZero));
    }

    /// <summary>The room between the glyphs: 6 in the pill, 4 without it (Tiles).</summary>
    public static int GlyphGap(bool pill) => pill ? 6 : 4;

    /// <summary>The panel's chips in their order: Ethernet only while a cable carries the internet, the microphone only where there is one.</summary>
    public static List<DockQuickChip> Chips(bool wired, bool mic) =>
        Enum.GetValues<DockQuickChip>().Where(c => c switch { DockQuickChip.Ethernet => wired, DockQuickChip.Mic => mic, _ => true }).ToList();

    /// <summary>The panel's width: wider than Crest's 360, so the chips' names fit on one line.</summary>
    public const int QuickWidth = 400;

    public const int ChipColumns = 4;

    /// <summary>The Quick Settings panel's size: 12 and a 1 px border round, then 12 apart: radios 60, the card of sliders (44 each, a brightness under its
    /// screen's name 48) over the
    /// sound output's 44 and its open list, the chips (a 48 tile over its name, 70, 10 apart) four to a row, footer 32.</summary>
    public static (double W, double H) QuickSize(bool radios, int screens, int outputs, int chips)
    {
        int lines = Math.Max(1, (int)Math.Ceiling(chips / (double)ChipColumns));
        int card = 12 + 44 + (screens > 1 ? screens * PageRow : screens * 44) + 1 + 44 + outputs * 40;
        var heights = new[] { radios ? 60 : 0, card, lines * 70 + (lines - 1) * 10, 32 }.Where(h => h > 0).ToList();
        return (QuickWidth, 26 + heights.Sum() + 12 * (heights.Count - 1));
    }

    public const int PageRow = 48, PageMaxRows = 6, ListMinRows = 5;

    /// <summary>A Wi-Fi, Bluetooth or mixer page: 12 and a 1 px border round, header 36, its rows (1 to 6), footer 32, 10 apart.</summary>
    public static (double W, double H) PageSize(int rows) => (QuickWidth, 26 + 36 + 10 + Math.Clamp(rows, 1, PageMaxRows) * PageRow + 10 + 32);

    /// <summary>A Wi-Fi or Bluetooth list's page: as tall as <see cref="ListMinRows"/> with fewer, so it neither shrinks to a strip nor jumps as they are found.</summary>
    public static (double W, double H) ListSize(int rows) => PageSize(Math.Max(ListMinRows, rows));
}
