using System.Runtime.InteropServices;
using System.Security.Principal;
using DeckIsland.Core;

namespace DeckIsland.Native;

// Keeps DeckIsland's environment variables as Windows has them now, since every app it starts receives a copy of its own.
// Explorer does the same for the apps it starts.
internal static class EnvironmentRefresh
{
    private static readonly object Gate = new();
    private static Dictionary<string, string>? _known;

    public static void Start() => Task.Run(() => { lock (Gate) _known ??= Read(); });

    // Windows announced a change (WM_SETTINGCHANGE, "Environment").
    public static void Changed() => Task.Run(() =>
    {
        lock (Gate)
        {
            if (Read() is not { } now) return;
            if (_known is { } known)
                foreach (var (name, value) in EnvironmentChanges.Between(known, now, Environment.GetEnvironmentVariable))
                    Environment.SetEnvironmentVariable(name, value);
            _known = now;
        }
    });

    // The variables a program started afresh for this user would have; null if Windows does not give them.
    internal static Dictionary<string, string>? Read()
    {
        using var user = WindowsIdentity.GetCurrent();
        if (!CreateEnvironmentBlock(out var block, user.Token, false)) return null;
        try
        {
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var at = block; Marshal.PtrToStringUni(at) is { Length: > 0 } line; at += (line.Length + 1) * 2)
                if (line.IndexOf('=') is > 0 and var split) all[line[..split]] = line[(split + 1)..];
            return all;
        }
        finally { DestroyEnvironmentBlock(block); }
    }

    [DllImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateEnvironmentBlock(out IntPtr block, IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool inherit);
    [DllImport("userenv.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyEnvironmentBlock(IntPtr block);
}
