using System.Management;

namespace DeckIsland.Native;

// The built-in screen's brightness through WMI (WmiMonitorBrightness), the one a laptop's keys change. External monitors answer
// nothing here, so the Quick Settings panel leaves its brightness row out on a desktop PC, as Crest does where it cannot set it.
// Each call can take a moment: callers run it off the UI thread.
internal static class MonitorBrightness
{
    /// <summary>0..100, or null when no screen answers.</summary>
    public static int? Read()
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (ManagementObject screen in search.Get())
                using (screen) return Convert.ToInt32(screen["CurrentBrightness"]);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
        return null;
    }

    public static void Set(int level)
    {
        try
        {
            using var methods = new ManagementClass(@"root\wmi", "WmiMonitorBrightnessMethods", null);
            foreach (ManagementObject screen in methods.GetInstances())
                using (screen) screen.InvokeMethod("WmiSetBrightness", [(uint)1, (byte)Math.Clamp(level, 0, 100)]);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
    }
}
