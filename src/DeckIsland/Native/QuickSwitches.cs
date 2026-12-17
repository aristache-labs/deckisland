using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DeckIsland.Native;

// The Quick Settings switches Windows keeps no public API for (Step 20), each through the per-user value Windows' own Settings writes:
// night light's state blob in the CloudStore, Nearby sharing's CDP policy, the display topology (SetDisplayConfig), and the
// accessibility tools as their own programs. Each returns whether it took; the panel opens the Settings page when one does not.
internal static class QuickSwitches
{
    // --- Night light: byte 18 of the state blob is 0x15 when on, 0x13 when off; on carries two more bytes (10 00) at 23, and bytes
    // 10..14 are a stamp Windows reads a change by.

    private const string NightKey = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

    public static bool? NightLightOn()
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(NightKey); return key?.GetValue("Data") is byte[] { Length: > 18 } data ? data[18] == 0x15 : null; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return null; }
    }

    public static bool SetNightLight(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(NightKey, writable: true);
            if (key?.GetValue("Data") is not byte[] { Length: > 24 } data) return false;
            bool now = data[18] == 0x15;
            if (now == on) return true;
            var next = new List<byte>(data);
            if (on) { next.InsertRange(23, [0x10, 0x00]); next[18] = 0x15; }
            else if (next[23] == 0x10 && next[24] == 0x00) { next.RemoveRange(23, 2); next[18] = 0x13; }
            else return false;
            for (int i = 10; i < 15; i++) { if (next[i] != 0xFF) { next[i]++; break; } next[i] = 0; }
            key.SetValue("Data", next.ToArray(), RegistryValueKind.Binary);
            return true;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException or ArgumentException) { return false; }
    }

    // --- Nearby sharing: 0 off, 1 my devices only, 2 everyone nearby; on sets my devices, as Windows' tile does the first time.

    private const string CdpKey = @"Software\Microsoft\Windows\CurrentVersion\CDP";

    public static bool NearbyOn()
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(CdpKey); return key?.GetValue("NearShareChannelUserAuthzPolicy") is int v && v != 0; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return false; }
    }

    public static bool SetNearby(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(CdpKey);
            key.SetValue("NearShareChannelUserAuthzPolicy", on ? 1 : 0, RegistryValueKind.DWord);
            if (on && key.GetValue("CdpSessionUserAuthzPolicy") is not (int and > 0)) key.SetValue("CdpSessionUserAuthzPolicy", 1, RegistryValueKind.DWord);
            return true;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return false; }
    }

    // --- Project: PC screen only, Duplicate, Extend, Second screen only (SDC_TOPOLOGY_*), as Win+P.

    public enum Projection { Internal = 1, Clone = 2, Extend = 4, External = 8 }

    public static Projection? CurrentProjection()
    {
        if (GetDisplayConfigBufferSizes(4 /* QDC_DATABASE_CURRENT */, out uint paths, out uint modes) != 0) return null;
        var pathBuffer = new byte[Math.Max(1, paths) * 72];
        var modeBuffer = new byte[Math.Max(1, modes) * 64];
        return QueryDisplayConfig(4, ref paths, pathBuffer, ref modes, modeBuffer, out uint topology) == 0 ? (Projection)topology : null;
    }

    public static bool SetProjection(Projection to) => SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, 0x80 /* SDC_APPLY */ | (uint)to) == 0;

    [DllImport("user32")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] pathArray, ref uint modes, byte[] modeArray, out uint topology);
    [DllImport("user32")] private static extern int SetDisplayConfig(uint paths, IntPtr pathArray, uint modes, IntPtr modeArray, uint flags);

    // --- Accessibility tools: each is its own program, on while it runs.

    public static bool Running(string process) => Process.GetProcessesByName(process).Length > 0;

    public static bool SetRunning(string process, string exe, bool on)
    {
        try
        {
            if (on) { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); return true; }
            foreach (var p in Process.GetProcessesByName(process)) using (p) p.CloseMainWindow();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    // Sticky keys through SystemParametersInfo, as the accessibility settings.
    [StructLayout(LayoutKind.Sequential)] private struct StickyKeys { public uint Size, Flags; }

    public static bool StickyOn()
    {
        var s = new StickyKeys { Size = 8 };
        return SystemParametersInfo(0x003A /* SPI_GETSTICKYKEYS */, 8, ref s, 0) && (s.Flags & 1) != 0;
    }

    public static bool SetSticky(bool on)
    {
        var s = new StickyKeys { Size = 8 };
        if (!SystemParametersInfo(0x003A, 8, ref s, 0)) return false;
        s.Flags = on ? s.Flags | 1 : s.Flags & ~1u;
        return SystemParametersInfo(0x003B /* SPI_SETSTICKYKEYS */, 8, ref s, 0x01 | 0x02);
    }

    [DllImport("user32", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint param, ref StickyKeys value, uint winIni);
}
