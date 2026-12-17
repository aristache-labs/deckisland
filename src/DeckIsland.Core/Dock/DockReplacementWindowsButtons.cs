using System.Globalization;

namespace DeckIsland.Core;

/// <summary>Where the mobile hotspot stands, as the bar reads it.</summary>
public enum DockHotspotState { Unknown, Off, On, Turning, Offline, Unsupported }

// The bar's Windows buttons (Step 23), after Crest's SysItems.tsx, toggles.ts and model.ts: what each says and when it shows. Pure;
// `t` is Loc.T, passed in so it can be tested.
public static class DockReplacementWindowsButtons
{
    /// <summary>A button that reads Windows' state reads it again as the pointer comes over it, at most this often.</summary>
    public static readonly TimeSpan HoverGap = TimeSpan.FromSeconds(2);
    /// <summary>The hotspot is read this often while it is on: Windows turns it off by itself after a while without devices.</summary>
    public static readonly TimeSpan HotspotEvery = TimeSpan.FromMinutes(1);
    /// <summary>The Recycle Bin's confirmation, as Crest's RECYCLE_SIZE.</summary>
    public static readonly (double W, double H) RecycleSize = (340, 272);
    /// <summary>The rows Recently opened lists at most.</summary>
    public const int RecentRows = 12;
    /// <summary>A switch shown off, or a button with nothing to act on: its glyph at this opacity.</summary>
    public const double Dim = 0.4;

    public static string RecycleName(long? items, Func<string, string, string> t) => items switch
    {
        null or <= 0 => t("回收站为空", "Recycle Bin is empty"),
        1 => t("回收站：1 项", "Recycle Bin: 1 item"),
        _ => t($"回收站：{items} 项", $"Recycle Bin: {items} items"),
    };

    /// <summary>What the bin's confirmation says before its red button empties it.</summary>
    public static string EmptyWarning(long? items, Func<string, string, string> t) => items switch
    {
        null or <= 0 => t("回收站为空", "The Recycle Bin is empty"),
        1 => t("1 项将被永久删除，无法撤销。", "1 item will be deleted permanently. This can't be undone."),
        _ => t($"{items} 项将被永久删除，无法撤销。", $"{items} items will be deleted permanently. This can't be undone."),
    };

    /// <summary>A size as the bin's "Frees 22.3 MB" writes it.</summary>
    public static string Size(long bytes, CultureInfo culture) => bytes switch
    {
        < 1 << 20 => (bytes / 1024.0).ToString("0.#", culture) + " KB",
        < 1 << 30 => (bytes / (double)(1 << 20)).ToString("0.#", culture) + " MB",
        _ => (bytes / (double)(1 << 30)).ToString("0.#", culture) + " GB",
    };

    /// <summary>What a click on Desktop icons does; not read yet, its plain name.</summary>
    public static string DeskIconsName(bool? shown, Func<string, string, string> t) => shown switch
    {
        null => t("桌面图标", "Desktop icons"),
        true => t("隐藏桌面图标", "Hide desktop icons"),
        false => t("显示桌面图标", "Show desktop icons"),
    };

    /// <summary>A click opens Windows' Mobile hotspot page instead of switching: it cannot be switched from here, or was never read.</summary>
    public static bool HotspotOpens(DockHotspotState state) => state is DockHotspotState.Unknown or DockHotspotState.Offline or DockHotspotState.Unsupported;

    public static string HotspotName(DockHotspotState state, int clients, Func<string, string, string> t)
    {
        string name = t("移动热点", "Mobile hotspot");
        return state switch
        {
            DockHotspotState.Offline => $"{name}: {t("未连接网络", "No connection")}",
            DockHotspotState.Unsupported => $"{name}: {t("这台电脑无法创建热点", "This PC can't create a hotspot")}",
            DockHotspotState.Off => t("打开移动热点", "Turn on mobile hotspot"),
            DockHotspotState.On when clients > 0 => t($"关闭移动热点，已连接 {clients} 台设备",
                clients == 1 ? "Turn off mobile hotspot, 1 device connected" : $"Turn off mobile hotspot, {clients} devices connected"),
            DockHotspotState.On => t("关闭移动热点", "Turn off mobile hotspot"),
            _ => name,
        };
    }

    /// <summary>Eject's name: with no drive to eject it says so; not read yet, its plain name.</summary>
    public static string EjectName(int? drives, Func<string, string, string> t) =>
        drives == 0 ? $"{t("弹出 USB 驱动器", "Eject USB drive")}: {t("没有 USB 驱动器", "No USB drive")}" : t("弹出 USB 驱动器", "Eject USB drive");

    public static string DndName(bool? on, Func<string, string, string> t) =>
        on is { } value ? $"{t("勿扰", "Do not disturb")}: {(value ? t("开", "On") : t("关", "Off"))}" : t("勿扰", "Do not disturb");

    /// <summary>What a click on the theme button does.</summary>
    public static string ThemeName(bool dark, Func<string, string, string> t) => dark ? t("打开浅色主题", "Turn on light theme") : t("打开深色主题", "Turn on dark theme");

    /// <summary>
    /// The input indicator's two lines, as Windows' by the tray: the language's three letters over the region ("ENG" over "US"); an
    /// input method takes the region's place by its short name. Null while there is one layout and the language is not Chinese,
    /// Japanese or Korean, as Crest leaves the button out then.
    /// </summary>
    public static (string Top, string Bottom)? InputLines(string tag, int layouts, string? method = null)
    {
        CultureInfo culture;
        try { culture = CultureInfo.GetCultureInfo(tag); }
        catch (CultureNotFoundException) { return null; }
        string language = culture.TwoLetterISOLanguageName;
        if (layouts <= 1 && language is not ("zh" or "ja" or "ko")) return null;
        string top = culture.ThreeLetterISOLanguageName.ToUpperInvariant();
        string region = tag.Split('-').LastOrDefault(part => part.Length == 2 && part.All(char.IsLetter))?.ToUpperInvariant() ?? "";
        return (top, method is { Length: > 0 } ? MethodShort(method) : region);
    }

    /// <summary>An input method's short name: its first Latin word's three letters ("Rime" → "RIM"), else its first two characters ("微信输入法" → "微信").</summary>
    public static string MethodShort(string name)
    {
        // shortcut: Crest also strips vendor and generic words ("Microsoft", "Input"); add them if a method reads badly.
        string s = name.Trim();
        int latin = 0;
        while (latin < s.Length && char.IsAsciiLetterOrDigit(s[latin])) latin++;
        return latin > 0 ? s[..Math.Min(3, latin)].ToUpperInvariant() : new string([.. s.Where(c => !char.IsWhiteSpace(c)).Take(2)]);
    }
}
