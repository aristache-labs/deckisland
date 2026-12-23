using System.Runtime.InteropServices;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

namespace DeckIsland;

// The network, the volume and the battery the new Dock's status item shows (Step 20), read every two seconds while the item is enabled, and
// at once when Windows says the network changed. Crest is told by events; shortcut: polled, upgrade to the audio endpoint's and the
// power notifications if the two-second lag matters.
public partial class App
{
    private DispatcherTimer? _dockStatusTimer;
    private bool _dockStatusReading;

    /// <summary>What the new Dock's status item shows; null parts until read.</summary>
    internal DockStatusState DockStatus { get; private set; } = new(null, null, null);
    /// <summary>The status changed: the bars draw their status items again.</summary>
    internal event Action? DockStatusChanged;

    private void ApplyDockStatus()
    {
        if (_liveDocks.Count == 0 || !DockReplacementItems.OnBar(DockReplacement.Settings.Zones, "status"))
        {
            _dockStatusTimer?.Stop();
            NetworkInformation.NetworkStatusChanged -= DockNetworkChanged;
            return;
        }
        if (_dockStatusTimer is { IsEnabled: true }) return;
        _dockStatusTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => ReadDockStatus(), Dispatcher);
        _dockStatusTimer.Start();
        NetworkInformation.NetworkStatusChanged += DockNetworkChanged;
        ReadDockStatus();
    }

    private void DockNetworkChanged(object? sender) => Dispatcher.BeginInvoke(ReadDockStatus);

    /// <summary>Reads at once, after a switch in the Quick Settings panel.</summary>
    internal void ReadDockStatusNow() => ReadDockStatus();

    private async void ReadDockStatus()
    {
        if (_dockStatusReading) return;
        _dockStatusReading = true;
        try
        {
            var next = new DockStatusState(ReadPower(), await ReadNetwork(), ReadSound(), Showcase.On ? default : await Task.Run(WindowsButtons.Privacy));
            if (next == DockStatus) return;
            DockStatus = next;
            DockStatusChanged?.Invoke();
        }
        finally { _dockStatusReading = false; }
    }

    private static DockPowerState? ReadPower()
    {
        if (!GetSystemPowerStatus(out var s)) return null;
        bool battery = (s.Flag & 128) == 0 && s.Flag != 255;
        int? percent = s.Percent <= 100 ? s.Percent : null;
        return new DockPowerState(battery, percent, (s.Flag & 8) != 0, s.AcLine == 1, s.Saver != 0);
    }

    private static DockSoundState? ReadSound()
    {
        if (Showcase.On) return new DockSoundState(Showcase.Volume, false);
        try { return new DockSoundState((int)Math.Round(AudioMixer.Level() * 100), AudioMixer.Muted()); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NullReferenceException) { return null; }
    }

    private static async Task<DockNetState> ReadNetwork()
    {
        if (Showcase.On) return new DockNetState(DockNetKind.Wireless, true, 4, Showcase.Ssid);
        bool? wifi = await QuickSystem.RadioOn(RadioKind.WiFi);
        try
        {
            if (NetworkInformation.GetInternetConnectionProfile() is { } profile
                && profile.GetNetworkConnectivityLevel() is NetworkConnectivityLevel.InternetAccess or NetworkConnectivityLevel.ConstrainedInternetAccess)
            {
                if (profile.IsWlanConnectionProfile)
                    return new DockNetState(DockNetKind.Wireless, wifi, profile.GetSignalBars() is { } bars ? bars : null, profile.WlanConnectionProfileDetails?.GetConnectedSsid());
                return new DockNetState(DockNetKind.Wired, wifi, null, null);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
        return new DockNetState(DockNetKind.None, wifi, null, null);
    }
}
