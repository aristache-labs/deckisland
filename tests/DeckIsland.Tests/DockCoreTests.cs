using DeckIsland.Core;

// The Dock's Core rules the bar relies on: the AppBar strip, the taskbar state, apps and pins, search commands and jump lists.
internal static class DockCoreTests
{
    internal static void Geometry(Action<string, bool> check)
    {
        check("Dock is off in the island's settings by default", !new DeckSettings().DockEnabled && Profiles.GlobalKeys.Contains(nameof(DeckSettings.DockEnabled)));
        var screen = new PixelRect(0, 0, 1920, 1080);
        check("Dock strip sits on the chosen edge",
            DockGeometry.Strip(screen, DockEdge.Bottom, 60) == new PixelRect(0, 1020, 1920, 1080) && DockGeometry.Strip(screen, DockEdge.Top, 60) == new PixelRect(0, 0, 1920, 60));
        check("Dock keeps its height on a strip the shell moved",
            DockGeometry.KeepHeight(new PixelRect(0, 900, 1920, 1040), DockEdge.Bottom, 60) == new PixelRect(0, 980, 1920, 1040));
        var state = new DockTaskbarState(2, true, 42);
        check("Dock taskbar state round-trips and rejects damage", DockTaskbarState.Parse(state.ToJson()) == state && DockTaskbarState.Parse("{ nope") is null);
    }

    internal static void Apps(Action<string, bool> check)
    {
        DockWindowInfo Win(long handle, string key, int z, bool minimized = false) => new(handle, key, key, "t" + handle, minimized, z);
        var pins = new List<(DockPin, string)> { (new DockPin("a.lnk", "A"), "a.exe"), (new DockPin("b.lnk", "B"), "b.exe"), (new DockPin("dup.lnk", "A again"), "a.exe") };
        var windows = new List<DockWindowInfo> { Win(10, "c.exe", 0), Win(11, "a.exe", 1), Win(12, "d.exe", 2), Win(13, "a.exe", 3) };
        var (apps, order) = DockApps.Build(pins, windows, ["d.exe"], 10, w => w.Key.ToUpperInvariant());
        const string packagedId = "Example.Package_abc!App";
        const string packagedLaunch = @"shell:AppsFolder\" + packagedId;
        var packaged = Win(20, packagedLaunch.ToLowerInvariant(), 0) with { Exe = "example.exe", AppId = packagedId };
        var (runningPackage, _) = DockApps.Build([], [packaged], [], 20, _ => "Example");
        var (pinnedPackage, _) = DockApps.Build([(new DockPin(packagedLaunch, "Example"), packaged.Key)], [packaged], [], 20, _ => "Example");
        var (legacyPackage, _) = DockApps.Build([(new DockPin(packaged.Exe, "Example"), packaged.Exe)], [packaged], [], 20, _ => "Example");
        check("Dock launches packaged apps by their shell identity and groups matching taskbar pins",
            runningPackage is [{ Launch: packagedLaunch, Open: true, Pinned: false }]
            && pinnedPackage is [{ Launch: packagedLaunch, Open: true, Pinned: true }]
            && legacyPackage is [{ Open: true, Pinned: true }]);
        check("Dock lists pins first, once per app, then running apps keeping their order",
            apps.Select(a => a.Key).SequenceEqual(["a.exe", "b.exe", "d.exe", "c.exe"]) && order.SequenceEqual(["d.exe", "c.exe"]));
        check("Dock groups an app's windows and marks the app in front",
            apps[0].Windows.Count == 2 && !apps[1].Open && apps[3].Active && apps[3].Name == "C.EXE" && apps[2].Launch == "d.exe");

        check("Dock click starts an app without windows", DockApps.Click(apps[1], 10).Kind == DockClickKind.Launch);
        check("Dock click brings the topmost window of an app behind", DockApps.Click(apps[0], 10) == new DockClick(DockClickKind.Focus, 11));
        check("Dock click minimizes the only window in front", DockApps.Click(apps[3], 10) == new DockClick(DockClickKind.Minimize, 10));
        check("Dock click cycles an app's windows", DockApps.Click(apps[0], 11) == new DockClick(DockClickKind.Focus, 13) && DockApps.Click(apps[0], 13) == new DockClick(DockClickKind.Focus, 11));

        var unpinned = DockApps.Unpin(pins, "a.exe");
        check("Dock unpins every pin of an app and pins once", unpinned.Count == 1 && unpinned[0].Name == "B"
            && DockApps.Pin(unpinned, new DockPin("B.LNK", "B")).Count == 1 && DockApps.Pin(unpinned, new DockPin("c.exe", "C")).Count == 2);
        var tiles = new List<DockApp> { apps[1], apps[3], apps[0], apps[2] };
        var arranged = DockApps.Arrange(pins, tiles);
        check("Dock drag keeps pins in their new order and pins a running app dropped among them",
            arranged.Select(p => p.Path).SequenceEqual(["b.lnk", "c.exe", "a.lnk"]) && arranged[1].Name == "C.EXE");
        check("Dock drag leaves running apps after the last pin unpinned", DockApps.Arrange(pins, [apps[0], apps[1], apps[2], apps[3]]).Count == 2);
        var ungrouped = DockApps.Ungroup(apps, 13);
        check("Dock gives each window its own tile with grouping off, and never pins one",
            ungrouped.Count == 5 && ungrouped[0].Windows.Count == 1 && ungrouped[1].Key == "a.exe#13" && ungrouped[1].Active && !ungrouped[0].Active
            && DockApps.Arrange(pins, ungrouped).All(p => !p.Path.Contains('#')));
    }

    internal static void Smart(Action<string, bool> check)
    {
        check("Dock search reads the volume and the dock's edge, size, auto-hide and lock",
            DockSmart.Parse("volume 30") is { Kind: DockCommandKind.Volume, Number: 30 } && DockSmart.Parse("Volum 150") is { Kind: DockCommandKind.Volume, Number: 100 }
            && DockSmart.Parse("dock to the top") is { Kind: DockCommandKind.Edge, Edge: DockEdge.Top } && DockSmart.Parse("muta bara jos") is { Kind: DockCommandKind.Edge, Edge: DockEdge.Bottom }
            && DockSmart.Parse("make the dock bigger").Kind == DockCommandKind.Bigger && DockSmart.Parse("dock mai mic").Kind == DockCommandKind.Smaller
            && DockSmart.Parse("auto-hide off") is { Kind: DockCommandKind.AutoHide, On: false }
            && DockSmart.Parse("unlock dock") is { Kind: DockCommandKind.Lock, On: false } && DockSmart.Parse("lock the dock") is { Kind: DockCommandKind.Lock, On: true });
        check("Dock search works out sums and leaves other text alone",
            DockSmart.Parse("2 + 3 * (4 - 1)") is { Kind: DockCommandKind.Answer, Text: "11" } && DockSmart.Sum("1/0") is null && DockSmart.Sum("12") is null
            && DockSmart.Sum("2+") is null && DockSmart.Parse("chrome").Kind == DockCommandKind.None && DockSmart.Parse("  ").Kind == DockCommandKind.None);
        check("Dock finds jump list files by the AppUserModelID's CRC-64, as Windows names them",
            DockJumpList.FileId("Microsoft.Windows.Explorer") == "f01b4d95cf55d32a" && DockJumpList.FileId("microsoft.windows.explorer") == "f01b4d95cf55d32a");
        foreach (int version in new[] { 1, 3, 4, 6 })
        {
            int entrySize = version == 1 ? 118 : 138;
            using var list = new MemoryStream(new byte[32 + 3 * entrySize]);
            using var writer = new BinaryWriter(list);
            writer.Write(version);
            writer.Write(3);
            for (int i = 0; i < 3; i++)
            {
                long offset = 32 + i * entrySize;
                list.Position = offset + 88;
                writer.Write(i + 10);
                list.Position = offset + 108;
                writer.Write(i == 1 ? -1 : 2 - i);
                list.Position = offset + (version == 1 ? 112 : 128);
                writer.Write((ushort)2);
            }
            byte[] bytes = list.ToArray();
            check($"Dock reads pinned DestList v{version} entries in pin order and skips truncated entries",
                DockJumpList.PinnedEntries(bytes).SequenceEqual([12u, 10u])
                && DockJumpList.PinnedEntries(bytes.AsSpan(0, bytes.Length - 1)).SequenceEqual([10u]));
        }
        check("Dock writes an exe's implicit AppUserModelID with its known folder's id, the longest folder first",
            DockJumpList.ImplicitAppId(@"C:\Users\a\AppData\Local\Programs\x\x.exe", [(@"C:\Users\a\AppData\Local", "{L}"), (@"C:\Users\a\AppData\Local\Programs", "{P}")]) == @"{P}\x\x.exe"
            && DockJumpList.ImplicitAppId(@"D:\Tools\t.exe", [(@"C:\Windows", "{W}")]) == @"D:\Tools\t.exe");
    }
}
