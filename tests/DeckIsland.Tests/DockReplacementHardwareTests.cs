using System.Globalization;
using DeckIsland.Core;
using H = DeckIsland.Core.DockReplacementHardware;

internal static class DockReplacementHardwareTests
{
    public static void Run(Action<string, bool> check)
    {
        var en = CultureInfo.GetCultureInfo("en-US");
        long G = 1L << 30;
        var c = new DockDrive("C:", 50 * G, 500 * G, false, true);
        var d = new DockDrive("D:", 5 * G, 100 * G, false, false);
        var e = new DockDrive("E:", 1 * G, 32 * G, true, false);
        var drives = new[] { e, d, c };

        check("Dock hardware: system drive", H.BarDisks(drives, "system") is [{ Letter: "C:" }]);
        check("Dock hardware: all drives, internal first", H.BarDisks(drives, "all").Select(x => x.Letter).SequenceEqual(["C:", "D:", "E:"]));
        check("Dock hardware: fullest drive", H.BarDisks(drives, "fullest") is [{ Letter: "E:" }] && H.BarDisks([], "all").Count == 0);
        check("Dock hardware: low space", H.LowSpace(d) && !H.LowSpace(c) && Math.Abs(H.UsedShare(c) - 0.9) < 1e-9);
        check("Dock hardware: disk sizes", H.DiskSize(512L << 20, en) == "512 MB" && H.DiskSize((long)(9.5 * G), en) == "9.5 GB"
            && H.DiskSize(120 * G, en) == "120 GB" && H.DiskSize(1800 * G, en) == "1.8 TB");

        check("Dock hardware: levels", H.OfShare(69) == 0 && H.OfShare(70) == 1 && H.OfShare(90) == 2 && H.TempLevel(false, 86) == 1
            && H.TempLevel(true, 90) == 2 && H.OfRate(12e6) == 1);
        check("Dock hardware: app figures", H.AppFigure(new("a", null, 4.24, 0), false, en) == "4.2%" && H.AppFigure(new("a", null, 37.4, 0), false, en) == "37%"
            && H.AppFigure(new("a", null, 0, 812L << 20), true, en) == "812M" && H.AppFigure(new("a", null, 0, 1434L << 20), true, en) == "1.4G");

        check("Dock hardware: battery parts", H.BatteryLit(null, 5) == 0 && H.BatteryLit(1, 5) == 1 && H.BatteryLit(60, 5) == 3 && H.BatteryLit(100, 10) == 10);
        check("Dock hardware: gauge needle", H.NeedleAngle(0) == -90 && H.NeedleAngle(50) == 0 && H.NeedleAngle(100) == 90);
        check("Dock hardware: battery figure", !H.BatteryFigured("ring", true) && H.BatteryFigured("cells", false) && !H.BatteryFigured("classic", false));

        var bt = new[] { new DockBtBattery("1", "Mouse", true, 80, false), new DockBtBattery("2", "Buds", true, 15, true),
            new DockBtBattery("3", "Pad", false, 5, false), new DockBtBattery("4", "Keys", true, null, false) };
        check("Dock hardware: lowest device", H.BtShown(bt, "lowest") is [{ Name: "Buds" }]);
        check("Dock hardware: devices by name", H.BtShown(bt, "devices").Select(x => x.Name).SequenceEqual(["Buds", "Mouse"]));

        var line = H.LinePoints([0, null, 100], 100);
        check("Dock hardware: line points", line.Count == 2 && line[0] == (0, 15) && line[1] == (40, 1));
        check("Dock hardware: network scale", H.NetMax([10, null], [20]) == H.NetFloor && H.NetMax([5e6], [1e6]) == 5e6);
        check("Dock hardware: temperatures grow in from the right", H.TempPoints([60]) is [{ X: 40 }]);
        check("Dock hardware: scrolling chart readings", H.Filled([1, 2], 3).SequenceEqual(new double?[] { 0, 1, 2 }) && H.Filled([1, 2, 3], 2).SequenceEqual(new double?[] { 2, 3 }));
        check("Dock hardware: rolling series", H.Push([1, 2, 3], 4, 3).SequenceEqual(new double?[] { 2, 3, 4 }) && H.Push([], 1, 3).Count == 1);
    }
}
