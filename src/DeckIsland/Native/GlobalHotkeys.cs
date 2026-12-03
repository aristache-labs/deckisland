using System.Runtime.InteropServices;
using System.Windows.Interop;
using DeckIsland.Core;

namespace DeckIsland.Native;

// Global hotkeys registered on a message-only window that the app owns for its whole run. The panels are closed and opened
// again when monitors change, so their windows cannot hold the registrations; this window has no monitor, no position and
// no DPI, and Explorer restarting does not affect it. A hotkey may hold several combinations, told apart by their slot (the
// resize shortcut's four arrow keys).
internal sealed class GlobalHotkeys : IDisposable
{
    // Slots per hotkey in the registration ids: room for more combinations than the four arrow keys need.
    private const int WmHotkey = 0x0312, ErrorHotkeyAlreadyRegistered = 1409, Slots = 8;
    private readonly HwndSource _source;
    private readonly HashSet<(HotkeyKind Kind, int Slot)> _registered = [];
    public event Action<HotkeyKind, int>? Pressed;
    // Module commands (App.Commands.cs, ported from BrimDeck) use the same window; their ids start here so they never collide
    // with a HotkeyKind's ids, and come from their slot in the caller's command list for one registration pass.
    private const int CommandBase = 0x4000;
    private readonly Dictionary<int, string> _commands = [];
    // Raised with the command id whose combination was pressed.
    public event Action<string>? CommandPressed;

    public HotkeyStatus RegisterCommand(int index, string commandId, uint fsModifiers, uint vk)
    {
        if (_commands.Remove(CommandBase + index)) UnregisterHotKey(_source.Handle, CommandBase + index);
        if (!RegisterHotKey(_source.Handle, CommandBase + index, fsModifiers, vk)) return Marshal.GetLastWin32Error() == ErrorHotkeyAlreadyRegistered ? HotkeyStatus.InUse : HotkeyStatus.Invalid;
        _commands[CommandBase + index] = commandId;
        return HotkeyStatus.Active;
    }

    // Every command registration goes at once, before a new pass registers its own.
    public void UnregisterCommands()
    {
        foreach (int id in _commands.Keys.ToList()) UnregisterHotKey(_source.Handle, id);
        _commands.Clear();
    }

    public GlobalHotkeys()
    {
        _source = new HwndSource(new HwndSourceParameters("DeckIsland.Hotkeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 0, Height = 0 }); // HWND_MESSAGE
        _source.AddHook(Hook);
    }

    // Registers a combination given as RegisterHotKey's values; Active, InUse when another program holds it, Invalid otherwise.
    public HotkeyStatus Register(HotkeyKind kind, uint fsModifiers, uint vk, int slot = 0)
    {
        Unregister(kind, slot);
        if (RegisterHotKey(_source.Handle, Id(kind, slot), fsModifiers, vk)) { _registered.Add((kind, slot)); return HotkeyStatus.Active; }
        return Marshal.GetLastWin32Error() == ErrorHotkeyAlreadyRegistered ? HotkeyStatus.InUse : HotkeyStatus.Invalid;
    }

    // Every combination of the hotkey.
    public void Unregister(HotkeyKind kind)
    {
        foreach (var (registered, slot) in _registered.Where(entry => entry.Kind == kind).ToList()) Unregister(registered, slot);
    }

    private void Unregister(HotkeyKind kind, int slot)
    {
        if (_registered.Remove((kind, slot))) UnregisterHotKey(_source.Handle, Id(kind, slot));
    }

    // The monitor under the mouse pointer, or the nearest one.
    public static IntPtr CursorMonitor() { GetCursorPos(out var point); return MonitorFromPoint(point, 2); }

    public void Dispose()
    {
        foreach (var (kind, slot) in _registered.ToList()) Unregister(kind, slot);
        UnregisterCommands();
        _source.RemoveHook(Hook); _source.Dispose();
    }

    private static int Id(HotkeyKind kind, int slot) => 0xB100 + (int)kind * Slots + slot;

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmHotkey) return IntPtr.Zero;
        foreach (var (kind, slot) in _registered)
            if (wParam.ToInt32() == Id(kind, slot)) { handled = true; Pressed?.Invoke(kind, slot); return IntPtr.Zero; }
        if (_commands.TryGetValue(wParam.ToInt32(), out var command)) { handled = true; CommandPressed?.Invoke(command); }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32")] private static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);
}
