using DeckIsland.Core;

// Crest's statusModel.test.ts and panelModel.test.ts cases.

internal static class DockReplacementStatusTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock status: " + name, ok);
        static string T(string zh, string en) => en;

        Is("bars", DockReplacementStatus.BarsGlyph(null) == DockNetGlyph.Wifi3 && DockReplacementStatus.BarsGlyph(4) == DockNetGlyph.Wifi3
            && DockReplacementStatus.BarsGlyph(3) == DockNetGlyph.Wifi2 && DockReplacementStatus.BarsGlyph(1) == DockNetGlyph.Wifi1 && DockReplacementStatus.BarsGlyph(0) == DockNetGlyph.Wifi0);
        Is("net glyph", DockReplacementStatus.NetGlyph(new(DockNetKind.Wired, true, null, null)) == DockNetGlyph.Wired
            && DockReplacementStatus.NetGlyph(new(DockNetKind.None, null, null, null)) == DockNetGlyph.Offline
            && DockReplacementStatus.NetGlyph(new(DockNetKind.None, true, null, null)) == DockNetGlyph.WifiUnlinked
            && DockReplacementStatus.NetGlyph(new(DockNetKind.None, false, null, null)) == DockNetGlyph.WifiOff);
        Is("cells", DockReplacementStatus.WifiBars(DockNetGlyph.Wifi0) == 1 && DockReplacementStatus.WifiBars(DockNetGlyph.Wifi3) == 4 && DockReplacementStatus.WifiBars(DockNetGlyph.WifiOff) == 0);
        Is("wifi tile", DockReplacementStatus.WifiTile(false, null).En == "Off"
            && DockReplacementStatus.WifiTile(true, new(DockNetKind.Wireless, true, 4, "Home")).Ssid == "Home"
            && DockReplacementStatus.WifiTile(true, new(DockNetKind.Wired, true, null, null)).En == "On"
            && DockReplacementStatus.WifiTile(true, null).En == "Not connected");
        Is("sound", DockReplacementStatus.SoundGlyph(null) is null && DockReplacementStatus.SoundGlyph(new(50, true)) == DockSoundGlyph.Muted
            && DockReplacementStatus.SoundGlyph(new(0, false)) == DockSoundGlyph.Muted && DockReplacementStatus.SoundGlyph(new(33, false)) == DockSoundGlyph.Low
            && DockReplacementStatus.SoundGlyph(new(34, false)) == DockSoundGlyph.Mid && DockReplacementStatus.SoundGlyph(new(67, false)) == DockSoundGlyph.High);
        DockBatteryTone? Tone(int? percent, bool charging, bool ac, bool saver) => DockReplacementStatus.BatteryTone(new(true, percent, charging, ac, saver));
        Is("battery colour", DockReplacementStatus.BatteryTone(new(false, 50, false, true, false)) is null
            && Tone(5, true, true, true) == DockBatteryTone.Charging && Tone(79, false, true, false) == DockBatteryTone.Charging
            && Tone(20, false, false, true) == DockBatteryTone.Low && Tone(21, false, false, true) == DockBatteryTone.Saver
            && Tone(21, false, false, false) == DockBatteryTone.Normal && Tone(null, false, false, false) == DockBatteryTone.Normal);
        Is("battery icon", DockReplacementStatus.BatteryIcon(100, false) == '\uE83F' && DockReplacementStatus.BatteryIcon(94, false) == '\uE859' && DockReplacementStatus.BatteryIcon(0, false) == '\uE850'
            && DockReplacementStatus.BatteryIcon(100, true) == '\uEA93' && DockReplacementStatus.BatteryIcon(90, true) == '\uE83E' && DockReplacementStatus.BatteryIcon(40, true) == '\uE85E');
        Is("name", DockReplacementStatus.Name(new(new(true, 64, true, true, false), new(DockNetKind.Wireless, true, 4, "Home"), new(30, false)), T)
            == "Wi-Fi: Home, Volume 30%, Battery 64%, charging" && DockReplacementStatus.Name(new(null, null, null), T) == "Status");
        Is("privacy", DockReplacementStatus.Name(new(null, null, new(30, false), (true, false, true)), T) == "Location in use, Microphone in use, Volume 30%"
            && DockReplacementStatus.PrivacyWords(new(null, null, null), T).Count == 0);
        Is("pill", DockReplacementStatus.Pill(44) == (30, 10) && DockReplacementStatus.GlyphGap(true) == 6 && DockReplacementStatus.GlyphGap(false) == 4);
        Is("chips", DockReplacementStatus.Chips(false, true).Count == 11 && DockReplacementStatus.Chips(true, false).Contains(DockQuickChip.Ethernet)
            && !DockReplacementStatus.Chips(true, false).Contains(DockQuickChip.Mic));
        Is("quick size", DockReplacementStatus.QuickSize(true, 1, 0, 11) == (400, 26 + 60 + 145 + 230 + 32 + 36)
            && DockReplacementStatus.QuickSize(false, 0, 2, 4).H == 26 + 181 + 70 + 32 + 24
            && DockReplacementStatus.QuickSize(true, 3, 0, 11).H - DockReplacementStatus.QuickSize(true, 1, 0, 11).H == 3 * DockReplacementStatus.PageRow - 44);
        Is("page size", DockReplacementStatus.PageSize(0).H == 26 + 36 + 10 + 48 + 10 + 32 && DockReplacementStatus.PageSize(20).H == 26 + 36 + 10 + 288 + 10 + 32);
        const string wifi = "<connectionType>ESS</connectionType><connectionMode>auto</connectionMode><keyMaterial>AB</keyMaterial>", bare = "<connectionType>ESS</connectionType>";
        Is("wifi profile auto-connect", DockWifiProfile.Auto(wifi) && DockWifiProfile.Auto(bare) && !DockWifiProfile.Auto(DockWifiProfile.WithAuto(bare, false))
            && DockWifiProfile.WithAuto(wifi, false) == wifi.Replace("auto", "manual") && DockWifiProfile.WithAuto(DockWifiProfile.WithAuto(wifi, false), true) == wifi);
        Is("list page size", DockReplacementStatus.ListSize(1) == DockReplacementStatus.PageSize(5) && DockReplacementStatus.ListSize(6) == DockReplacementStatus.PageSize(6));
    }
}
