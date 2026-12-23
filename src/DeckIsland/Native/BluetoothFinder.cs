using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace DeckIsland.Native;

// Looks for Bluetooth devices that are not paired yet, while the Bluetooth page shows: searching takes the radio's time from headphones.
internal sealed class BluetoothFinder
{
    public enum DeviceKind { Other, Computer, Phone, Audio, Display, Input }
    /// <summary><paramref name="Plain"/>: only heard as a low-energy beacon, as most things nobody wants to pair are.</summary>
    public sealed record Found(string Id, string Name, DeviceKind Kind, bool Plain);

    private const string Major = "System.Devices.Aep.Bluetooth.Cod.Major", Minor = "System.Devices.Aep.Bluetooth.Cod.Minor";
    private readonly List<DeviceWatcher> _watchers = [];
    private readonly Dictionary<string, (DeviceInformation Info, bool Plain)> _found = [];
    private int _searching, _version;

    public bool Running => _watchers.Count > 0;
    public bool Searching => Volatile.Read(ref _searching) > 0;
    /// <summary>Goes up with every change; the page is drawn again when it has.</summary>
    public int Version => Volatile.Read(ref _version);

    public List<Found> Devices()
    {
        lock (_found)
            return [.. _found.Values.Where(d => !string.IsNullOrWhiteSpace(d.Info.Name)).OrderBy(d => d.Plain).ThenBy(d => d.Info.Name)
                .DistinctBy(d => d.Info.Name).Select(d => new Found(d.Info.Id, d.Info.Name, KindOf(d.Info), d.Plain))];
    }

    public void Start()
    {
        if (Running) return;
        Watch(BluetoothDevice.GetDeviceSelectorFromPairingState(false), plain: false);
        Watch(BluetoothLEDevice.GetDeviceSelectorFromPairingState(false), plain: true);
    }

    public void Stop()
    {
        foreach (var watcher in _watchers)
            try { if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop(); }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
        lock (_found) { _watchers.Clear(); _found.Clear(); _searching = 0; }
    }

    private void Watch(string selector, bool plain)
    {
        try
        {
            var watcher = DeviceInformation.CreateWatcher(selector, [Major, Minor], DeviceInformationKind.AssociationEndpoint);
            // What a stopped watcher still says is not for the next search.
            watcher.Added += (w, info) => Change(w, () => _found[info.Id] = (info, plain));
            watcher.Updated += (w, update) => Change(w, () => { if (_found.TryGetValue(update.Id, out var known)) known.Info.Update(update); });
            watcher.Removed += (w, update) => Change(w, () => _found.Remove(update.Id));
            watcher.EnumerationCompleted += (w, _) => Change(w, () => _searching--);
            lock (_found) { _watchers.Add(watcher); _searching++; }
            watcher.Start();
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    private void Change(DeviceWatcher watcher, Action change)
    {
        lock (_found)
        {
            if (!_watchers.Contains(watcher)) return;
            change();
            _version++;
        }
    }

    // The Bluetooth class of device: its major class, and for audio and video the minor ones with a screen.
    private static DeviceKind KindOf(DeviceInformation info)
    {
        int Read(string key) => info.Properties.TryGetValue(key, out object? value) && value is not null ? Convert.ToInt32(value) : 0;
        return Read(Major) switch
        {
            1 => DeviceKind.Computer, 2 => DeviceKind.Phone, 4 => Read(Minor) is 14 or 15 ? DeviceKind.Display : DeviceKind.Audio, 5 => DeviceKind.Input, _ => DeviceKind.Other,
        };
    }

    /// <summary>Pairs a device that asks for nothing more than a yes; one with a code to type or compare answers RequiredHandlerNotRegistered.</summary>
    public static async Task<DevicePairingResultStatus> Pair(string id)
    {
        try
        {
            var info = await DeviceInformation.CreateFromIdAsync(id, [], DeviceInformationKind.AssociationEndpoint);
            var pairing = info.Pairing.Custom;
            pairing.PairingRequested += (_, request) => request.Accept();
            return (await pairing.PairAsync(DevicePairingKinds.ConfirmOnly)).Status;
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { return DevicePairingResultStatus.Failed; }
    }
}
