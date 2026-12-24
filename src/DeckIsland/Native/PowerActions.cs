using System.Runtime.InteropServices;

namespace DeckIsland.Native;

internal enum PowerAction { Lock, Sleep, Hibernate, Restart, ShutDown }

// Locking, sleeping and turning off the PC, as Start's power menu does it: never forced, so an app with unsaved work can still stop a
// restart or a shutdown.
internal static class PowerActions
{
    /// <summary>What runs an action; checks and drawings put a stand-in here, so that they can never reach Windows.</summary>
    internal static Func<PowerAction, bool> Runner = Run;
    /// <summary>What this PC offers, in the menu's order. Replaceable as <see cref="Runner"/> is.</summary>
    internal static Func<IReadOnlyList<PowerAction>> Offered = Available;

    /// <summary>The two that end the session, which ask first.</summary>
    public static bool Asks(PowerAction action) => action is PowerAction.Restart or PowerAction.ShutDown;

    private static IReadOnlyList<PowerAction> Available()
    {
        // SYSTEM_POWER_CAPABILITIES: S1 to S3 at 3 to 5, Modern Standby (AoAc) at 20.
        var state = new byte[128];
        bool sleep = GetPwrCapabilities(state) && (state[3] | state[4] | state[5] | state[20]) != 0;
        var actions = new List<PowerAction> { PowerAction.Lock };
        if (sleep) actions.Add(PowerAction.Sleep);
        if (IsPwrHibernateAllowed()) actions.Add(PowerAction.Hibernate);
        actions.Add(PowerAction.Restart); actions.Add(PowerAction.ShutDown);
        return actions;
    }

    // Sleeping returns only once the PC is awake again, so this is called off the UI thread.
    private static bool Run(PowerAction action) => action switch
    {
        PowerAction.Lock => LockWorkStation(),
        PowerAction.Sleep => AllowShutdown() && SetSuspendState(false, false, false),
        PowerAction.Hibernate => AllowShutdown() && SetSuspendState(true, false, false),
        PowerAction.Restart => AllowShutdown() && ExitWindowsEx(ExitReboot, PlannedReason),
        PowerAction.ShutDown => AllowShutdown() && ExitWindowsEx(ExitPowerOff | ExitHybrid, PlannedReason),
        _ => false
    };

    private const uint ExitReboot = 0x2, ExitPowerOff = 0x8, ExitHybrid = 0x400000, PlannedReason = 0x80000000;

    // The user has the right to turn off the PC, but a process holds it switched off until it asks.
    private static bool AllowShutdown()
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x28, out var token)) return false;
        try
        {
            var privileges = new TokenPrivileges { Count = 1, Attributes = 2 };
            return LookupPrivilegeValue(null, "SeShutdownPrivilege", out privileges.Luid)
                && AdjustTokenPrivileges(token, false, ref privileges, 0, 0, 0) && Marshal.GetLastWin32Error() == 0;
        }
        finally { CloseHandle(token); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges { public uint Count; public long Luid; public uint Attributes; }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool LockWorkStation();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool ExitWindowsEx(uint flags, uint reason);
    [DllImport("powrprof.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool noWakeEvents);
    [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool GetPwrCapabilities([Out] byte[] capabilities);
    [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool IsPwrHibernateAllowed();
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(nint token, bool disableAll, ref TokenPrivileges state, uint length, nint previous, nint returned);
}
