using System.Runtime.InteropServices;

namespace DeckIsland.Native;

// Connects and disconnects a paired Bluetooth audio device, as Windows' own Quick Settings does: each of the device's audio endpoints
// (speakers, headset microphone), connected or not, leads through its topology to the Bluetooth audio driver's filter, which takes
// KSPROPERTY_ONESHOT_RECONNECT and _DISCONNECT. The filter is found by the device's address in its id. Devices other than audio
// have no such call: Windows connects them by itself, so the panel opens Bluetooth settings for those.
internal static class BluetoothAudioLink
{
    private static readonly Guid BtAudioSet = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
    private const uint Reconnect = 0, Disconnect = 1, PropertyGet = 1, AllStates = 0xF, InProc = 1;

    /// <summary>Whether any of the device's audio endpoints took the call; false for a device with none.</summary>
    public static bool Connect(ulong address, bool connect)
    {
        if (address == 0) return false;
        string hex = address.ToString("x12");
        bool any = false;
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            for (int flow = 0; flow <= 1; flow++)
            {
                if (enumerator.EnumAudioEndpoints(flow, AllStates, out var devices) != 0) continue;
                devices.GetCount(out uint count);
                for (uint i = 0; i < count; i++)
                    if (devices.Item(i, out var device) == 0) any |= Send(device, hex, connect ? Reconnect : Disconnect);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { }
        return any;
    }

    private static bool Send(IMMDevice device, string address, uint id)
    {
        try
        {
            var topologyId = typeof(IDeviceTopology).GUID;
            if (device.Activate(ref topologyId, InProc, IntPtr.Zero, out var topologyObject) != 0) return false;
            var topology = (IDeviceTopology)topologyObject;
            topology.GetConnectorCount(out uint connectors);
            for (uint c = 0; c < connectors; c++)
            {
                if (topology.GetConnector(c, out var connector) != 0) continue;
                if (connector.GetDeviceIdConnectedTo(out var filter) != 0 || !filter.Contains(address, StringComparison.OrdinalIgnoreCase)) continue;
                if (connector.GetConnectedTo(out var other) != 0 || other is not IPart part) continue;
                var ksId = typeof(IKsControl).GUID;
                if (part.Activate(InProc, ref ksId, out var ksObject) != 0) continue;
                var property = new KsProperty { Set = BtAudioSet, Id = id, Flags = PropertyGet };
                if (((IKsControl)ksObject).KsProperty(ref property, (uint)Marshal.SizeOf<KsProperty>(), IntPtr.Zero, 0, out _) >= 0) return true;
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)] private struct KsProperty { public Guid Set; public uint Id, Flags; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumeratorCom;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IMMDeviceCollection devices); }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint count); [PreserveSig] int Item(uint index, out IMMDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result); }

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceTopology { [PreserveSig] int GetConnectorCount(out uint count); [PreserveSig] int GetConnector(uint index, out IConnector connector); }

    [ComImport, Guid("9c2c4058-23f5-41de-877a-df3af236a09e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IConnector
    {
        [PreserveSig] int GetType(out int type);
        [PreserveSig] int GetDataFlow(out int flow);
        [PreserveSig] int ConnectTo(IConnector other);
        [PreserveSig] int Disconnect();
        [PreserveSig] int IsConnected(out bool connected);
        [PreserveSig] int GetConnectedTo(out IConnector other);
        [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("AE2DE0E4-5BCA-4F2D-AA46-5D13F8FDB3A9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPart
    {
        [PreserveSig] int GetName(out IntPtr name);
        [PreserveSig] int GetLocalId(out uint id);
        [PreserveSig] int GetGlobalId(out IntPtr id);
        [PreserveSig] int GetPartType(out int type);
        [PreserveSig] int GetSubType(out Guid subType);
        [PreserveSig] int GetControlInterfaceCount(out uint count);
        [PreserveSig] int GetControlInterface(uint index, out IntPtr control);
        [PreserveSig] int EnumPartsIncoming(out IntPtr parts);
        [PreserveSig] int EnumPartsOutgoing(out IntPtr parts);
        [PreserveSig] int GetTopologyObject(out IntPtr topology);
        [PreserveSig] int Activate(uint context, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKsControl { [PreserveSig] int KsProperty(ref KsProperty property, uint length, IntPtr data, uint dataLength, out uint returned); }
}
