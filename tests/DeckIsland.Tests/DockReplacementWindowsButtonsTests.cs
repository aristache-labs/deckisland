using DeckIsland.Core;

internal static class DockReplacementWindowsButtonsTests
{
    public static void Run(Action<string, bool> check)
    {
        string T(string zh, string en) => en;
        check("Dock Windows buttons: recycle names", DockReplacementWindowsButtons.RecycleName(0, T) == "Recycle Bin is empty"
            && DockReplacementWindowsButtons.RecycleName(1, T) == "Recycle Bin: 1 item" && DockReplacementWindowsButtons.RecycleName(7, T) == "Recycle Bin: 7 items"
            && DockReplacementWindowsButtons.RecycleName(null, T) == "Recycle Bin is empty");
        check("Dock Windows buttons: empty warning", DockReplacementWindowsButtons.EmptyWarning(2, T).StartsWith("2 items will be deleted permanently", StringComparison.Ordinal)
            && DockReplacementWindowsButtons.EmptyWarning(0, T) == "The Recycle Bin is empty");
        check("Dock Windows buttons: desktop icons", DockReplacementWindowsButtons.DeskIconsName(true, T) == "Hide desktop icons"
            && DockReplacementWindowsButtons.DeskIconsName(false, T) == "Show desktop icons" && DockReplacementWindowsButtons.DeskIconsName(null, T) == "Desktop icons");
        check("Dock Windows buttons: hotspot opens settings when unusable", DockReplacementWindowsButtons.HotspotOpens(DockHotspotState.Unknown)
            && DockReplacementWindowsButtons.HotspotOpens(DockHotspotState.Offline) && !DockReplacementWindowsButtons.HotspotOpens(DockHotspotState.Off)
            && !DockReplacementWindowsButtons.HotspotOpens(DockHotspotState.On));
        check("Dock Windows buttons: hotspot names", DockReplacementWindowsButtons.HotspotName(DockHotspotState.Off, 0, T) == "Turn on mobile hotspot"
            && DockReplacementWindowsButtons.HotspotName(DockHotspotState.On, 2, T) == "Turn off mobile hotspot, 2 devices connected"
            && DockReplacementWindowsButtons.HotspotName(DockHotspotState.On, 1, T) == "Turn off mobile hotspot, 1 device connected"
            && DockReplacementWindowsButtons.HotspotName(DockHotspotState.Offline, 0, T) == "Mobile hotspot: No connection");
        check("Dock Windows buttons: eject names", DockReplacementWindowsButtons.EjectName(0, T) == "Eject USB drive: No USB drive"
            && DockReplacementWindowsButtons.EjectName(1, T) == "Eject USB drive" && DockReplacementWindowsButtons.EjectName(null, T) == "Eject USB drive");
        check("Dock Windows buttons: theme and dnd", DockReplacementWindowsButtons.ThemeName(true, T) == "Turn on light theme"
            && DockReplacementWindowsButtons.DndName(true, T) == "Do not disturb: On" && DockReplacementWindowsButtons.DndName(null, T) == "Do not disturb");
        check("Dock Windows buttons: input lines", DockReplacementWindowsButtons.InputLines("it-IT", 2) == ("ITA", "IT")
            && DockReplacementWindowsButtons.InputLines("en-US", 1) is null && DockReplacementWindowsButtons.InputLines("zh-CN", 1) == ("ZHO", "CN")
            && DockReplacementWindowsButtons.InputLines("zh-CN", 1, "微信输入法") == ("ZHO", "微信"));
        var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        check("Dock Windows buttons: sizes", DockReplacementWindowsButtons.Size(512, en) == "0.5 KB"
            && DockReplacementWindowsButtons.Size(23_383_244, en) == "22.3 MB" && DockReplacementWindowsButtons.Size(3L << 30, en) == "3 GB");
        check("Dock Windows buttons: method short names", DockReplacementWindowsButtons.MethodShort("Rime") == "RIM"
            && DockReplacementWindowsButtons.MethodShort("搜狗输入法") == "搜狗");
    }
}
