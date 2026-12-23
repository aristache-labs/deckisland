using System.Runtime.InteropServices;
using DeckIsland.Core;

namespace DeckIsland.Native;

// The networks Windows has saved, through its WLAN API: WinRT can neither forget one nor tell whether it joins by itself.
// shortcut: a profile is found by the network's name, which Windows gives it; look it up by SSID if renamed ones ("Home 2") must count.
internal static class WifiProfiles
{
    private const int InterfaceSize = 532; // WLAN_INTERFACE_INFO: a GUID, 256 characters and a state
    private const uint UserProfile = 2;

    [DllImport("wlanapi")] private static extern uint WlanOpenHandle(uint version, nint reserved, out uint negotiated, out nint client);
    [DllImport("wlanapi")] private static extern uint WlanCloseHandle(nint client, nint reserved);
    [DllImport("wlanapi")] private static extern uint WlanEnumInterfaces(nint client, nint reserved, out nint list);
    [DllImport("wlanapi")] private static extern void WlanFreeMemory(nint memory);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)]
    private static extern uint WlanGetProfile(nint client, in Guid adapter, string name, nint reserved, out nint xml, ref uint flags, out uint access);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)]
    private static extern uint WlanSetProfile(nint client, in Guid adapter, uint flags, string xml, string? security, bool overwrite, nint reserved, out uint reason);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)]
    private static extern uint WlanDeleteProfile(nint client, in Guid adapter, string name, nint reserved);

    /// <summary>Whether Windows joins the saved network by itself; null when it has not saved it.</summary>
    public static bool? Auto(string ssid) => With<bool?>(ssid, null, (_, _, xml, _) => DockWifiProfile.Auto(xml));

    /// <summary>Saves that; true as well when there is nothing to change.</summary>
    public static bool SetAuto(string ssid, bool auto) => With(ssid, true, (client, adapter, xml, flags) =>
        DockWifiProfile.Auto(xml) == auto || WlanSetProfile(client, adapter, flags & UserProfile, DockWifiProfile.WithAuto(xml, auto), null, true, 0, out _) == 0);

    public static bool Forget(string ssid) => With(ssid, false, (client, adapter, _, _) => WlanDeleteProfile(client, adapter, ssid, 0) == 0);

    private static T With<T>(string ssid, T none, Func<nint, Guid, string, uint, T> act)
    {
        if (WlanOpenHandle(2, 0, out _, out nint client) != 0) return none;
        try
        {
            if (WlanEnumInterfaces(client, 0, out nint list) != 0) return none;
            try
            {
                for (int i = 0, count = Marshal.ReadInt32(list); i < count; i++)
                {
                    var adapter = Marshal.PtrToStructure<Guid>(list + 8 + i * InterfaceSize);
                    uint flags = 0;
                    if (WlanGetProfile(client, adapter, ssid, 0, out nint text, ref flags, out _) != 0) continue;
                    string xml = Marshal.PtrToStringUni(text) ?? "";
                    WlanFreeMemory(text);
                    return act(client, adapter, xml, flags);
                }
                return none;
            }
            finally { WlanFreeMemory(list); }
        }
        finally { WlanCloseHandle(client, 0); }
    }
}
