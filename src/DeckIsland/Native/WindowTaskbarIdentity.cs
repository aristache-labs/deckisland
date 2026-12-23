using System.Runtime.InteropServices;

namespace DeckIsland.Native;

// A process that carries a package id groups every window under the package and draws the package logo; the settings window
// then showed as an empty grey tile whatever icon it set. A window id of its own makes the taskbar use the window's icon.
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
            store.Commit();
            Marshal.ReleaseComObject(store);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or MarshalDirectiveException) { }
        SetIcons(window, exe);
    }

    // WPF sets the window icon again while the window is being shown, after SourceInitialized. Call this once the window is
    // on screen so the taskbar button uses the exe icon, and ask the taskbar to add the button if it skipped the window.
    public static void Show(nint window)
    {
        string? exe = Environment.ProcessPath;
        if (window == 0 || exe is null) return;
        SetIcons(window, exe);
        try
        {
            var taskbar = (ITaskbarList)new TaskbarList();
            taskbar.HrInit();
            taskbar.AddTab(window);
            Marshal.ReleaseComObject(taskbar);
        }
        // Windows answers "not implemented" while its taskbar is not taking requests (seen after Explorer restarted).
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidComObjectException or NotImplementedException) { }
    }

    // WPF's Window.Icon left the taskbar's small icon unset, so the button drew blank. Use the exe's own large and small icons.
    private static nint _large, _small;
    private static void SetIcons(nint window, string exe)
    {
        if (SHDefExtractIcon(exe, 0, 0, out var large, out var small, 32 | 16 << 16) != 0) return;
        if (large != 0) { SendMessage(window, 0x80, 1, large); if (_large != 0 && _large != large) DestroyIcon(_large); _large = large; }
        if (small != 0) { SendMessage(window, 0x80, 0, small); SendMessage(window, 0x80, 2, small); if (_small != 0 && _small != small) DestroyIcon(_small); _small = small; }
    }

    private static void Set(IPropertyStore store, uint property, string value)
    {
        var key = new PropertyKey { Format = AppUserModel, Id = property };
        // PROPVARIANT is 24 bytes on x64. A shorter struct lets SetValue read past it, and the taskbar then drops the window.
        var variant = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(value) }; // VT_LPWSTR
        try { store.SetValue(ref key, ref variant); }
        finally { PropVariantClear(ref variant); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] private struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Pointer; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] private class TaskbarList;
    [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList
    {
        void HrInit();
        void AddTab(nint window);
        void DeleteTab(nint window);
        void ActivateTab(nint window);
        void SetActiveAlt(nint window);
    }

    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint window, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHDefExtractIcon(string file, int index, uint flags, out nint large, out nint small, uint size);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
}
