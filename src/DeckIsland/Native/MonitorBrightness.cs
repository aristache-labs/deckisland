using System.Collections.Concurrent;
using System.Management;
using System.Runtime.InteropServices;
using DeckIsland.Core;

namespace DeckIsland.Native;

// The screens' brightness: the built-in one through WMI (WmiMonitorBrightness, the one a laptop's keys change), the others through
// DDC/CI, asked over their cable. A monitor that answers neither is left out. Read can take a moment: callers run it off the UI thread.
internal static class MonitorBrightness
{
    /// <summary>Id: the WMI instance of the built-in screen, the device path of another; Level 0..100. Windows reports changes of the built-in one only.</summary>
    public sealed record Screen(string Id, string Name, int Level, bool BuiltIn);

    private const byte BrightnessCode = 0x10;
    // Each monitor's own maximum, as it last said it.
    private static readonly ConcurrentDictionary<string, uint> Maxima = new();
    private static readonly ConcurrentDictionary<string, NewestWrite<int>> Writes = new();

    public static List<Screen> Read()
    {
        var builtIn = ReadBuiltIn();
        var screens = builtIn.Select(b => new Screen(b.Instance, Loc.T("内置显示器", "Built-in display"), b.Level, true)).ToList();
        foreach (var display in Displays.Current())
        {
            if (builtIn.Any(b => DockBrightness.Same(display.Id, b.Instance))) continue;
            int? level = null;
            OnMonitor(display.Handle, monitor =>
            {
                // A monitor busy with something else now and then misses a question.
                for (int attempt = 0; attempt < 2 && level is null; attempt++)
                    if (GetVCPFeatureAndVCPFeatureReply(monitor, BrightnessCode, 0, out uint now, out uint maximum) && DockBrightness.Percent(now, maximum) is { } percent)
                    { level = percent; Maxima[display.Id] = maximum; }
                return level is not null;
            });
            if (level is { } known) screens.Add(new Screen(display.Id, display.Name, known, false));
        }
        var names = DockBrightness.Names([.. screens.Select(s => s.Name)]);
        return [.. screens.Select((s, i) => s with { Name = names[i] })];
    }

    /// <summary>Returns at once: a dragged slider sends more values than a monitor takes, so only the newest is written.</summary>
    public static void Set(string id, int level) => Writes.GetOrAdd(id, key => new NewestWrite<int>(value => Write(key, value))).Send(level);

    private static void Write(string id, int level)
    {
        if (!Maxima.TryGetValue(id, out uint maximum)) { WriteBuiltIn(id, level); return; }
        if (Displays.Current().FirstOrDefault(d => d.Id == id) is { } display)
            OnMonitor(display.Handle, monitor => SetVCPFeature(monitor, BrightnessCode, DockBrightness.Raw(level, maximum)));
    }

    // A mirrored screen has more than one monitor behind it: until one has done it.
    private static void OnMonitor(nint screen, Func<nint, bool> act)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(screen, out uint count) || count == 0) return;
        var monitors = new PhysicalMonitor[count];
        if (!GetPhysicalMonitorsFromHMONITOR(screen, count, monitors)) return;
        try { foreach (var monitor in monitors) if (act(monitor.Handle)) return; }
        finally { DestroyPhysicalMonitors(count, monitors); }
    }

    private static List<(string Instance, int Level)> ReadBuiltIn()
    {
        var found = new List<(string, int)>();
        try
        {
            using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (ManagementObject screen in search.Get())
                using (screen) found.Add(((string)screen["InstanceName"], Convert.ToInt32(screen["CurrentBrightness"])));
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException) { }
        return found;
    }

    private static void WriteBuiltIn(string instance, int level)
    {
        try
        {
            using var methods = new ManagementClass(@"root\wmi", "WmiMonitorBrightnessMethods", null);
            foreach (ManagementObject screen in methods.GetInstances())
                using (screen)
                    if ((string)screen["InstanceName"] == instance) screen.InvokeMethod("WmiSetBrightness", [(uint)1, (byte)Math.Clamp(level, 0, 100)]);
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException) { }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    private struct PhysicalMonitor
    {
        public nint Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }
    [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint screen, out uint count);
    [DllImport("dxva2.dll")] private static extern bool GetPhysicalMonitorsFromHMONITOR(nint screen, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitors(uint count, PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] private static extern bool GetVCPFeatureAndVCPFeatureReply(nint monitor, byte code, nint type, out uint value, out uint maximum);
    [DllImport("dxva2.dll")] private static extern bool SetVCPFeature(nint monitor, byte code, uint value);
}
