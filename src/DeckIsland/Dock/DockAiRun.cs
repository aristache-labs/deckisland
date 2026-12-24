using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;
using DeckIsland.Core;
using DeckIsland.Native;
using Windows.Devices.Radios;

namespace DeckIsland;

// What a command of the AI's list does here, with the same calls as Quick Settings and the search; and how it is said.
internal static class DockAiRun
{
    private static readonly Guid KeyId = new("6f0f3d5e-6c0b-4b0e-9a35-2f1f5d0c7a11");

    /// <summary>The address, model and key when "Ask AI" can be used; a service on this PC needs no key.</summary>
    public static (Uri Address, string Model, string Key)? Setup(App app)
    {
        var s = app.DockReplacement.Settings;
        if (DockAiCommands.Address(s.SearchAiAddress) is not { } address || s.SearchAiModel.Length == 0) return null;
        string key = ReadKey(app, address);
        return key.Length > 0 || address.IsLoopback ? (address, s.SearchAiModel, key) : null;
    }

    public static string ReadKey(App app, Uri address)
    {
        try { return DockAiCommands.KeyFor(app.Secrets.Read(KeyId), address); }
        catch (Exception ex) when (ex is CryptographicException or System.IO.IOException or UnauthorizedAccessException or FormatException or System.Text.Json.JsonException) { return ""; }
    }

    /// <summary>Keeps the key for this service; an empty one is forgotten. False when it could not be kept.</summary>
    public static bool WriteKey(App app, Uri address, string key)
    {
        try { app.Secrets.Write(KeyId, key.Length == 0 ? "" : DockAiCommands.Bind(key, address)); return true; }
        catch (Exception ex) when (ex is CryptographicException or System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return false; }
    }

    public static string Problem(DockAiProblem problem) => problem switch
    {
        DockAiProblem.Address => Loc.T("该地址转到了别处，请检查服务地址。", "The address leads elsewhere. Check the service address."),
        DockAiProblem.Key => Loc.T("服务拒绝了密钥。", "The service refused the key."),
        DockAiProblem.Model => Loc.T("找不到该地址或模型。", "The address or the model was not found."),
        DockAiProblem.Busy => Loc.T("服务繁忙，或额度已用完。", "The service is busy, or the quota is used up."),
        DockAiProblem.Refused => Loc.T("服务未能回答。", "The service could not answer."),
        DockAiProblem.Offline => Loc.T("无法连接到服务。", "The service could not be reached."),
        DockAiProblem.Slow => Loc.T("服务没有及时回答。", "The service took too long."),
        DockAiProblem.Unreadable => Loc.T("模型的回答不是命令。请换一个模型。", "The model did not answer with a command. Try another model."),
        _ => Loc.T("没有对应的命令。请换一种说法。", "No command matches that. Try other words.")
    };

    /// <summary>The command as a short order; what the confirmation asks and what is said once it is done.</summary>
    public static string Say(DockAiCommand c)
    {
        string Switch(string zh, string en) => c.On ? Loc.T($"开启{zh}", $"Turn on {en}") : Loc.T($"关闭{zh}", $"Turn off {en}");
        return c.Kind switch
        {
            DockAiKind.Volume => Loc.T($"音量设为 {c.Number}%", $"Set the volume to {c.Number}%"),
            DockAiKind.Brightness => Loc.T($"亮度设为 {c.Number}%", $"Set the brightness to {c.Number}%"),
            DockAiKind.Mute => c.On ? Loc.T("静音", "Mute the sound") : Loc.T("取消静音", "Unmute the sound"),
            DockAiKind.Wifi => Switch("Wi-Fi", "Wi-Fi"), DockAiKind.Bluetooth => Switch("蓝牙", "Bluetooth"), DockAiKind.Airplane => Switch("飞行模式", "airplane mode"),
            DockAiKind.NightLight => Switch("夜间模式", "night light"), DockAiKind.DoNotDisturb => Switch("勿扰", "do not disturb"), DockAiKind.EnergySaver => Switch("节能模式", "energy saver"),
            DockAiKind.DarkMode => c.On ? Loc.T("使用深色模式", "Use dark mode") : Loc.T("使用浅色模式", "Use light mode"),
            DockAiKind.Media => c.Text switch { "next" => Loc.T("下一首", "Next track"), "previous" => Loc.T("上一首", "Previous track"), "pause" => Loc.T("暂停", "Pause"), _ => Loc.T("播放", "Play") },
            DockAiKind.OpenApp => Loc.T($"打开 {c.Text}", $"Open {c.Text}"),
            DockAiKind.Weather => Loc.T("查看天气", "Tell the weather"),
            _ => Loc.T("打开设置", "Open Settings")
        };
    }

    /// <summary>The weather as one line, from the reading already kept: it needs no weather widget on the bar.</summary>
    public static string WeatherLine(App app) => app.CurrentWeather is { } r && app.Settings.WeatherEnabled
        ? $"{r.Place.Name}: {DockReplacementWeather.Temp(r.Temperature, app.Settings.Weather.Temperature)}, {MainWindow.WeatherCondition(r.Code, r.Daylight).Condition}"
        : Loc.T("暂无天气。请在“天气”设置中开启并选择城市。", "No weather to show. Turn it on and choose a city in the Weather settings.");

    /// <summary>Does it; false when Windows or the player did not take it. apps: the PC's own list, the only place an app is opened from.</summary>
    public static async Task<bool> Run(App app, DockAiCommand c, IReadOnlyList<(string Name, string Path)> apps)
    {
        try
        {
            switch (c.Kind)
            {
                case DockAiKind.Volume:
                    using (var volume = SystemVolume.Open()) { if (volume is null) return false; volume.Level = c.Number / 100f; }
                    return true;
                case DockAiKind.Mute: return Mute(c.On);
                case DockAiKind.Brightness: Brightness(app, c.Number); return true;
                case DockAiKind.Wifi: return await QuickSystem.SetRadio(RadioKind.WiFi, c.On);
                case DockAiKind.Bluetooth: return await QuickSystem.SetRadio(RadioKind.Bluetooth, c.On);
                case DockAiKind.Airplane: return QuickSystem.SetAirplane(c.On);
                case DockAiKind.NightLight: return QuickSwitches.SetNightLight(c.On);
                case DockAiKind.DoNotDisturb: return QuickSystem.SetDoNotDisturb(c.On);
                case DockAiKind.EnergySaver: return await QuickSystem.SetEnergySaver(c.On);
                case DockAiKind.DarkMode: return WindowsButtons.SetDark(c.On);
                case DockAiKind.Media:
                    if (app.Media is not { Current: { } track } media) return false;
                    // Play and pause are one key: pressed only when it changes something.
                    if (c.Text is "play" or "pause" && track.State == MediaState.Playing == (c.Text == "play")) return true;
                    await media.CommandAsync(track.Id, c.Text switch { "next" => MediaCommand.Next, "previous" => MediaCommand.Previous, _ => MediaCommand.PlayPause });
                    return true;
                case DockAiKind.OpenApp:
                    if (DockAiCommands.App(c.Text, apps) is not { } found) return false;
                    DockAppWindows.Launch(found.Path); return true;
                case DockAiKind.OpenSettings:
                    app.OpenSettingsPage(c.Text switch
                    {
                        "dock" => SettingsWindow.DockSettingsPage, "widgets" => SettingsWindow.DockWidgetsPage, "appearance" => SettingsWindow.DockAppearancePage, "shortcuts" => SettingsWindow.HotkeysPage,
                        "calendar" => SettingsWindow.AgendaSettingsPage, "mail" => SettingsWindow.MailSettingsPage, "devices" => SettingsWindow.DevicesSettingsPage, _ => 0
                    });
                    return true;
                default: return false;
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return false; }
    }

    public static bool Mute(bool on)
    {
        try { AudioMixer.SetMuted(on); return true; }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { return false; }
    }

    // Reading the screens can take a moment (DDC/CI).
    public static async void Brightness(App app, int level)
    {
        var screens = await Task.Run(MonitorBrightness.Read);
        foreach (var screen in screens) MonitorBrightness.Set(screen.Id, level);
        if (screens.Any(screen => !screen.BuiltIn)) app.ShowBrightness(level);
    }

    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase)
    { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".heif", ".avif", ".tif", ".tiff", ".mp4", ".mov", ".mkv", ".avi", ".wmv", ".webm", ".m4v" };

    /// <summary>Windows' own picture of a photo or video; null for another file, or one that is only online.</summary>
    public static BitmapSource? Preview(string path)
    {
        // Offline, recall on open, recall on data access: reading it would download it.
        const int online = 0x1000 | 0x40000 | 0x400000;
        if (!Pictures.Contains(System.IO.Path.GetExtension(path))) return null;
        try { return ((int)System.IO.File.GetAttributes(path) & online) != 0 ? null : ShellIcons.Thumbnail(path, 320); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { return null; }
    }
}
