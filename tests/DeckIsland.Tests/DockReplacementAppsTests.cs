using DeckIsland.Core;

// Crest's tasks.rs tests for which bar lists a window and when a click minimizes.
internal static class DockReplacementAppsTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock apps: " + name, ok);
        nint[] bars = [1, 2];
        nint? here = 1, there = 2;
        const DockAppsOn Own = DockAppsOn.OwnMonitor, Main = DockAppsOn.MainAndOwnMonitor, All = DockAppsOn.AllMonitors;
        Is("own monitor's bar only", DockReplacementApps.Shows(Own, false, here, 1, bars) && !DockReplacementApps.Shows(Own, true, there, 1, bars));
        Is("and the main bar", DockReplacementApps.Shows(Main, true, there, 1, bars) && !DockReplacementApps.Shows(Main, false, there, 1, bars));
        Is("every bar", DockReplacementApps.Shows(All, false, there, 1, bars));
        Is("never one not listed", !DockReplacementApps.Shows(All, true, null, 1, bars));
        Is("no bar of its own: main bar", DockReplacementApps.Shows(Own, true, 2, 1, [1]));
        Is("another bar never takes it", !DockReplacementApps.Shows(Own, false, 2, 3, [1, 3]));
        Is("with its own bar it stays there", !DockReplacementApps.Shows(Own, true, 2, 1, [1, 2]));

        Is("minimizes the app in front", DockReplacementApps.ToggleMinimizes(7, 7, false));
        Is("minimized comes back", !DockReplacementApps.ToggleMinimizes(7, 7, true));
        Is("behind comes forward", !DockReplacementApps.ToggleMinimizes(7, 8, false));
        Is("nothing in front", !DockReplacementApps.ToggleMinimizes(7, null, false));

        var a = new DockWindowInfo(1, "a", "a.exe", "A", false, 0);
        var b = new DockWindowInfo(2, "a", "a.exe", "A2", false, 1);
        DockApp[] apps = [new("a", "A", false, "a.exe", [a, b], true), new("p", "P", true, "p.lnk", [], false), new("c", "C", false, "c.exe", [b with { Key = "c" }], false)];
        var only1 = DockReplacementApps.ForBar(apps, w => w.Handle == 1);
        Is("bar keeps only its windows", only1.Count == 2 && only1[0].Windows.Count == 1 && only1[0].Active);
        Is("pinned app stays without windows", only1.Any(x => x.Key == "p"));
        Is("running app elsewhere goes", only1.All(x => x.Key != "c"));
        Is("active stays with a window here", DockReplacementApps.ForBar(apps, w => w.Handle == 2).First(x => x.Key == "a").Active);
        Is("not active without a window here", !DockReplacementApps.ForBar([apps[0]], w => false).Any());
    }
}
