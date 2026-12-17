using System.Diagnostics;
using System.Runtime.InteropServices;
using DeckIsland.Core;

namespace DeckIsland.Native;

/// <summary>A Windows key for the new Dock's bar: Win+number with its modifiers, Win+T (by 1) and Win+Shift+T (by -1), Win+B.</summary>
internal abstract record DockBarKey
{
    public sealed record Number(int N, DockKeyMods Mods) : DockBarKey;
    public sealed record Apps(int By) : DockBarKey;
    public sealed record Tray : DockBarKey;
}

// The new Dock's Windows keys (Step 17), as Crest's keys.rs offers them: Win+1..9 and Win+0 (with Shift, Ctrl, Ctrl+Shift or Alt),
// Win+T, Win+Shift+T and Win+B. Explorer keeps these for its own taskbar and RegisterHotKey cannot take them; Crest edits Explorer's
// DisabledHotkeys and restarts Explorer, while DeckIsland's legacy Dock took them with a low-level keyboard hook (DockKeys), which
// needs neither: the hook sees them first and keeps them from Explorer. It runs on the UI thread and only reads key codes.
internal sealed class DockBarKeys : IDisposable
{
    private const int WhKeyboardLl = 13, WmKeyDown = 0x100, WmSysKeyDown = 0x104, WmKeyUp = 0x101, WmSysKeyUp = 0x105, LlkhfInjected = 0x10;
    private const int VkLeftWindows = 0x5B, VkRightWindows = 0x5C, Vk0 = 0x30, Vk9 = 0x39, VkT = 0x54, VkB = 0x42, VkShift = 0x10, VkControl = 0x11, VkAlt = 0x12;
    // An unassigned key, pressed while Windows is held so that its release does not open Start.
    private const byte VkUnassigned = 0xE8;
    private const uint KeyUp = 2;

    [StructLayout(LayoutKind.Sequential)] private struct KeyInfo { public int Key, Scan, Flags, Time; public nint Extra; }
    private delegate nint HookProc(int code, nint message, ref KeyInfo info);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookEx(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, ref KeyInfo info);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);

    private readonly HookProc _proc;
    private readonly Action<DockBarKey> _pressed;
    private nint _hook;
    // The key taken last, until its key-up: held keys repeat, and the bar acts once.
    private int _held;

    // Windows refused the keyboard hook: the keys stay with Windows.
    public bool Failed => _hook == 0;
    public DockBarKeys(Action<DockBarKey> pressed)
    {
        _pressed = pressed;
        _proc = Hook;
        using var module = Process.GetCurrentProcess().MainModule;
        _hook = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(module?.ModuleName), 0);
    }

    private nint Hook(int code, nint message, ref KeyInfo info)
    {
        if (code >= 0 && (message == WmKeyUp || message == WmSysKeyUp) && info.Key == _held) _held = 0;
        if (code >= 0 && (message == WmKeyDown || message == WmSysKeyDown) && (info.Flags & LlkhfInjected) == 0 && WindowsHeld()
            && Read(info.Key) is { } key)
        {
            if (info.Key == _held) return 1;
            _held = info.Key;
            keybd_event(VkUnassigned, 0, 0, 0); keybd_event(VkUnassigned, 0, KeyUp, 0);
            // Acted on after the hook returns: the hook must answer quickly.
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => _pressed(key));
            return 1;
        }
        return CallNextHookEx(_hook, code, message, ref info);
    }

    private static DockBarKey? Read(int key)
    {
        bool shift = Down(VkShift), ctrl = Down(VkControl), alt = Down(VkAlt);
        if (key is >= Vk0 and <= Vk9)
        {
            DockKeyMods? mods = (shift, ctrl, alt) switch
            {
                (false, false, false) => DockKeyMods.Plain, (true, false, false) => DockKeyMods.Shift, (false, true, false) => DockKeyMods.Ctrl,
                (true, true, false) => DockKeyMods.CtrlShift, (false, false, true) => DockKeyMods.Alt, _ => null,
            };
            return mods is { } m ? new DockBarKey.Number(key == Vk0 ? 10 : key - Vk0, m) : null;
        }
        if (key == VkT && !ctrl && !alt) return new DockBarKey.Apps(shift ? -1 : 1);
        if (key == VkB && !shift && !ctrl && !alt) return new DockBarKey.Tray();
        return null;
    }

    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    private static bool WindowsHeld() => Down(VkLeftWindows) || Down(VkRightWindows);

    public void Dispose()
    {
        if (_hook != 0) { UnhookWindowsHookEx(_hook); _hook = 0; }
    }
}
