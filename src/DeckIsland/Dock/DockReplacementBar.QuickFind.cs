using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;
using DeckIsland.Native;
using Windows.Devices.Enumeration;

namespace DeckIsland;

// The Bluetooth page's New devices: what is near and not paired, found while the page shows, with Pair for the one clicked.
internal sealed partial class DockReplacementBar
{
    private readonly BluetoothFinder _finder = new();
    private int _finderSeen;
    private bool _btAll;

    // Called while the panel follows the system: searches only with the page in view, and draws what was found since.
    private void FindBluetooth()
    {
        bool wanted = Panel.OpenKey == "status" && _quickPage == QuickPage.Bluetooth && Quick.Bluetooth == true && !Showcase.On;
        if (!wanted) { if (_finder.Running) _finder.Stop(); return; }
        _finder.Start();
        if (_finder.Version == _finderSeen) return;
        _finderSeen = _finder.Version;
        _quickRefresh?.Invoke();
    }

    private IEnumerable<FrameworkElement> NewBluetoothRows()
    {
        var found = _finder.Devices().Where(d => _btDevices?.Any(known => known.Name == d.Name) != true).ToList();
        var shown = found.Where(d => _btAll || !d.Plain).ToList();
        yield return SectionHead(Loc.T("新设备", "New devices"), _finder.Searching ? Loc.T("正在搜索…", "Searching…") : null);
        if (shown.Count == 0) yield return Line(_finder.Searching ? Loc.T("请将设备置于配对模式", "Put your device in pairing mode") : Loc.T("未找到新设备", "No new devices found"));
        foreach (var device in shown) yield return NewDeviceRow(device);
        if (!_btAll && found.Count == shown.Count) yield break;
        string all = _btAll ? Loc.T("显示较少设备", "Show fewer devices") : Loc.T("显示所有设备", "Show all devices");
        var text = QuickText(all, 12.5, FontWeights.SemiBold);
        text.Margin = new Thickness(10, 0, 10, 0);
        var more = QuickButton(text, all, () => { _btAll = !_btAll; Panel.Swap(QuickSize(), QuickView(), quiet: true); });
        more.Height = 36;
        more.HorizontalAlignment = HorizontalAlignment.Left;
        yield return more;
    }

    private FrameworkElement NewDeviceRow(BluetoothFinder.Found d)
    {
        var (glyph, kind) = d.Kind switch
        {
            BluetoothFinder.DeviceKind.Computer => ("\uE7F8", Loc.T("电脑", "Computer")),
            BluetoothFinder.DeviceKind.Phone => ("\uE8EA", Loc.T("手机", "Phone")),
            BluetoothFinder.DeviceKind.Audio => ("\uE7F6", Loc.T("音频", "Audio")),
            BluetoothFinder.DeviceKind.Display => ("\uE7F4", Loc.T("显示器", "Display")),
            BluetoothFinder.DeviceKind.Input => ("\uE765", Loc.T("输入设备", "Input")),
            _ => ("", Loc.T("设备", "Device")),
        };
        var pair = _btOpen == d.Id && !RowBusy(d.Id) ? PillButton(Loc.T("配对", "Pair"), () => PairBluetooth(d), primary: true) : null;
        return PageRow(glyph.Length > 0 ? QuickIcon(glyph, 17, QuickInk) : BluetoothRune(17, QuickInk), d.Name, RowNote(d.Id) ?? kind, pair,
            () => { _btOpen = _btOpen == d.Id ? null : d.Id; Panel.Swap(QuickSize(), QuickView(), quiet: true); });
    }

    private async void PairBluetooth(BluetoothFinder.Found d)
    {
        _rowNote = (d.Id, Loc.T("正在配对…", "Pairing…"), true);
        Panel.Swap(QuickSize(), QuickView(), quiet: true);
        var status = await BluetoothFinder.Pair(d.Id);
        _btOpen = null;
        // One with a code to type or compare is left to Windows, which shows it.
        bool code = status == DevicePairingResultStatus.RequiredHandlerNotRegistered;
        if (code) QuickSystem.OpenSettings("bluetooth");
        EndRowNote(d.Id, status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired ? ""
            : code ? Loc.T("需要配对码，已打开设置", "Needs a code; Settings opened") : Loc.T("无法配对，请确认处于配对模式", "Couldn't pair; is it in pairing mode?"));
        LoadBluetooth();
    }
}
