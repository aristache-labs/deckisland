using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DeckIsland.Core;
using Microsoft.Win32;
using Windows.Networking.NetworkOperators;

namespace DeckIsland.Native;

// What the bar's Windows buttons (Step 23) ask of Windows that Quick Settings (QuickSystem) and DockShell do not already: the
// Windows-key shortcuts Windows' own buttons answer to, the dark theme, the Recycle Bin's count and emptying, the drives that plug
// in and their eject, the Recent folder, the input language of the window in front, whether the microphone, camera or location are
// in use, and the hotspot's state.
internal static class WindowsButtons
{
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
    private const byte VkWin = 0x5B, VkTab = 0x09, VkSpace = 0x20, VkW = 0x57, VkN = 0x4E;
    private const uint KeyUp = 2;

    private static void WinPlus(byte key)
    {
        keybd_event(VkWin, 0, 0, 0); keybd_event(key, 0, 0, 0);
        keybd_event(key, 0, KeyUp, 0); keybd_event(VkWin, 0, KeyUp, 0);
    }

    public static void TaskView() => WinPlus(VkTab);
    public static void Widgets() => WinPlus(VkW);
    public static void InputSwitcher() => WinPlus(VkSpace);
    public static void NotificationCentre() => WinPlus(VkN);
    public static void OnScreenKeyboard() => DockAppWindows.Launch("osk.exe");

    // --- The theme: Windows and its apps dark or light, as Settings → Personalization → Colours ---

    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeout(nint window, uint message, nint wParam, string lParam, uint flags, uint timeout, out nint result);

    public static bool SetDark(bool dark)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Personalize))
            {
                key.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
                key.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            }
            // Tells the shell and the apps, as Settings does (HWND_BROADCAST, WM_SETTINGCHANGE, SMTO_ABORTIFHUNG).
            SendMessageTimeout(0xFFFF, 0x001A, 0, "ImmersiveColorSet", 2, 200, out _);
            return true;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    // --- The Recycle Bin ---

    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct RecycleInfo { public int Size; public long Bytes, Items; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string? root, ref RecycleInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBin(nint window, string? root, uint flags);

    /// <summary>The bin's items and bytes on every drive; null when Windows does not answer.</summary>
    public static (long Items, long Bytes)? RecycleBin()
    {
        var info = new RecycleInfo { Size = Marshal.SizeOf<RecycleInfo>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? (info.Items, info.Bytes) : null;
    }

    /// <summary>Empties it for good: the panel's red button already asked (no confirmation, no progress, no sound).</summary>
    public static bool EmptyRecycleBin() => SHEmptyRecycleBin(0, null, 0x1 | 0x2 | 0x4) is 0 or unchecked((int)0x8000FFFF);

    // --- Drives that plug in ---

    public sealed record Removable(string Letter, string Name);

    public static List<Removable> Removables()
    {
        var list = new List<Removable>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Removable || !drive.IsReady) continue;
                string letter = drive.Name[..2];
                list.Add(new(letter, $"{(drive.VolumeLabel.Length > 0 ? drive.VolumeLabel : "USB")} ({letter})"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }

    /// <summary>Asks Explorer to eject the drive, as its Eject verb does; true once the drive is gone, false while something holds it.</summary>
    public static async Task<bool> Eject(string letter)
    {
        await Task.Run(() =>
        {
            if (Type.GetTypeFromProgID("Shell.Application") is not { } type) return;
            object? shell = null;
            try
            {
                shell = Activator.CreateInstance(type);
                dynamic computer = type.InvokeMember("NameSpace", System.Reflection.BindingFlags.InvokeMethod, null, shell, [17])!;
                computer.ParseName(letter + "\\")?.InvokeVerb("Eject");
            }
            catch (Exception ex) when (ex is COMException or System.Reflection.TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
            finally { if (shell is not null) Marshal.ReleaseComObject(shell); }
        });
        // Explorer answers before Windows lets the drive go.
        for (int i = 0; i < 15; i++)
        {
            if (!Removables().Exists(d => d.Letter == letter)) return true;
            await Task.Delay(200);
        }
        return false;
    }

    // --- Recently opened: the shortcuts in Windows' Recent folder, newest first ---

    /// <summary>The recent items, newest first; null while Windows keeps no list ("Show recently opened items" off).</summary>
    public static List<(string Title, string Path)>? Recent(int count)
    {
        // A showcase lists none of the user's files.
        if (Core.Showcase.On) return [];
        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
            if (key?.GetValue("Start_TrackDocs") is 0) return null;
        try
        {
            var folder = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent));
            return [.. folder.EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(count)
                .Select(f => (Path.GetFileNameWithoutExtension(f.Name), f.FullName))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    // --- The input language of the window in front ---

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int count, nint[]? list);

    /// <summary>The language tag of the window in front's layout ("it-IT") and how many layouts Windows has.</summary>
    public static (string Tag, int Layouts) Input()
    {
        uint thread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        int language = (int)(GetKeyboardLayout(thread) & 0xFFFF);
        string tag;
        try { tag = System.Globalization.CultureInfo.GetCultureInfo(language).Name; }
        catch (System.Globalization.CultureNotFoundException) { tag = ""; }
        return (tag, GetKeyboardLayoutList(0, null));
    }

    // --- Privacy: what an app uses now ---

    /// <summary>Whether the microphone, the camera and the location are in use, as Windows' icons by the tray.</summary>
    public static (bool Mic, bool Camera, bool Location) Privacy() => (InUse("microphone"), InUse("webcam"), LocationInUse());

    // Most apps ask for the location in well under a second: shown a little longer, as Windows does, or a reading every two seconds misses it.
    private static readonly TimeSpan LocationLinger = TimeSpan.FromSeconds(5);

    private static bool InUse(string capability) => Read(() => App.LiveApps(capability).Any(name => !CallAudio.IsDeckIsland(name)));
    // DeckIsland's own weather and the services count, as in Windows.
    private static bool LocationInUse() => Read(() => App.LiveApps("location", LocationLinger).Any() || App.LiveApps("location", LocationLinger, machine: true).Any());

    private static bool Read(Func<bool> used)
    {
        try { return used(); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    // --- The mobile hotspot ---

    public static (DockHotspotState State, int Clients) Hotspot()
    {
        try
        {
            if (Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile() is not { } profile) return (DockHotspotState.Offline, 0);
            if (NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile) != TetheringCapability.Enabled)
                return (DockHotspotState.Unsupported, 0);
            var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
            return manager.TetheringOperationalState switch
            {
                TetheringOperationalState.On => (DockHotspotState.On, (int)manager.ClientCount),
                TetheringOperationalState.Off => (DockHotspotState.Off, 0),
                TetheringOperationalState.InTransition => (DockHotspotState.Turning, 0),
                _ => (DockHotspotState.Unknown, 0),
            };
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or ArgumentException) { return (DockHotspotState.Unknown, 0); }
    }

    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}
