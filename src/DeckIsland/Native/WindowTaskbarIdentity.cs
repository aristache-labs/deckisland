using System.Runtime.InteropServices;

namespace DeckIsland.Native;

// Gives one window its own taskbar identity with the program's icon. A process that carries a package id (the notification
// package, scripts/notifications) groups every window under the package and draws the package logo; the settings window then
// showed as an empty grey tile whatever icon it set. A window id of its own makes the taskbar use the window's icon.
internal static class WindowTaskbarIdentity
{
    private static readonly Guid AppUserModel = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    public static void Apply(nint window, string id, string displayName)
    {
        string? exe = Environment.ProcessPath;
        if (window == 0 || exe is null) return;
        var iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"); // IPropertyStore
        try
        {
            if (SHGetPropertyStoreForWindow(window, ref iid, out var store) != 0 || store is null) return;
            // Windows reads the relaunch properties as a set: all three, or none of them.
            Set(store, 5, id);
            Set(store, 2, "\"" + exe + "\"");
            Set(store, 4, displayName);
            Set(store, 3, exe + ",0");
            Marshal.ReleaseComObject(store);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or MarshalDirectiveException) { }
    }

    private static void Set(IPropertyStore store, uint property, string value)
    {
        var key = new PropertyKey { Format = AppUserModel, Id = property };
        var variant = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(value) }; // VT_LPWSTR
        try { store.SetValue(ref key, ref variant); }
        finally { Marshal.FreeCoTaskMem(variant.Pointer); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Explicit)] private struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Pointer; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }

    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint window, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);
}
