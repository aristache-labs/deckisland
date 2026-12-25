using System.Text.Json;
using DeckIsland.Core;

internal static class DockReplacementSettingsTests
{
    public static void Run(Action<string, bool> check)
    {
        var defaults = new DockReplacementSettings();
        check("Replacement Dock's main bar draws every item",
            new[] { "weather", "clock", "tool:calc", "sys:widgets", "sys:search", "tray" }.All(id => DockReplacementItems.ShowsOn(id, true, false)));
        check("Replacement Dock's other bars draw no widgets or tools",
            !DockReplacementItems.ShowsOn("weather", false, true) && !DockReplacementItems.ShowsOn("tool:calc", false, true));
        check("Replacement Dock's other bars draw the clock only when asked",
            !DockReplacementItems.ShowsOn("clock", false, false) && DockReplacementItems.ShowsOn("clock", false, true));
        check("Replacement Dock's other bars keep Windows' main-only buttons off",
            !DockReplacementItems.ShowsOn("sys:widgets", false, false) && !DockReplacementItems.ShowsOn("sys:hotspot", false, false)
            && DockReplacementItems.ShowsOn("sys:search", false, false) && DockReplacementItems.ShowsOn("sys:taskview", false, false));
        check("Replacement Dock's other bars keep Start, apps, tray, status and DeckIsland",
            new[] { "start", "apps", "tray", "status", "deckisland" }.All(id => DockReplacementItems.ShowsOn(id, false, false)));
        check("Bar items: with widgets on every taskbar the other bars draw widgets, tools and the clock, but not the main-only Windows buttons",
            new[] { "weather", "clock", "tool:calc" }.All(id => DockReplacementItems.ShowsOn(id, false, false, true)) && !DockReplacementItems.ShowsOn("sys:widgets", false, false, true));
        var own = new DockReplacementSettings { OtherWidgets = DockOtherWidgets.Different };
        var start = own.ForBar(false, "two");
        check("Bar items: the main bar, and others with no or the same widgets, keep the one layout",
            ReferenceEquals(own.ForBar(true, "one"), own) && ReferenceEquals(defaults.ForBar(false, "two"), defaults));
        check("Bar items: another bar with its own layout starts as the main one without its widgets",
            start.Zones.Right.SequenceEqual(["tray", "status", "deckisland"]) && start.Zones.Center.SequenceEqual(["start", "apps"]) && own.Zones.Right.Contains("clock"));
        own.SetZones(false, "two", DockReplacementItems.Add(start.Zones, "cpuram", DockZone.Left));
        check("Bar items: each monitor keeps its own layout and the main one stays",
            own.ForBar(false, "two").Zones.Left.SequenceEqual(["cpuram"]) && own.ForBar(false, "three").Zones.Left.Count == 0
            && !own.Zones.Left.Contains("cpuram") && own.OnAnyBar("cpuram") && !defaults.OnAnyBar("cpuram"));
        var two = new DockReplacementSettings { OtherWidgets = DockOtherWidgets.Same };
        two.ArrangeSeparately(["two"]);
        check("Bar items: arranging separately starts from what the other screen shows",
            two.OtherWidgets == DockOtherWidgets.Different && two.ShownOn("two").Right.Contains("weather"));
        two.MoveItem(null, "two", "weather", DockZone.Left, null);
        check("Bar items: an item dragged to another screen moves there",
            two.ShownOn("two").Left.SequenceEqual(["weather"]) && !two.Zones.Right.Contains("weather") && !two.ShownOn("two").Right.Contains("weather"));
        two.MoveItem("two", null, "weather", DockZone.Right, "clock");
        check("Bar items: and back, before the item it is dropped on",
            two.Zones.Right.IndexOf("weather") == two.Zones.Right.IndexOf("clock") - 1 && !two.ShownOn("two").Left.Contains("weather"));
        two.MoveItem(null, "two", "start", DockZone.Left, null);
        check("Bar items: Start stays on its screen", two.Zones.Center.Contains("start") && !two.ShownOn("two").Left.Contains("start"));
        check("Replacement Dock uses the Crest default geometry",
            defaults.Edge == DockEdge.Bottom && defaults.Shape == DockBarShape.Floating &&
            defaults.Height == 44 && defaults.IconSize == 24 && defaults.WidgetScale == 100 &&
            defaults.Background == DockBarBackground.Island && defaults.Transparency == 0 &&
            defaults.Glass == DockBarGlass.Off && !defaults.KeepRoom && defaults.GlassFps == 10);
        check("Replacement Dock orders the default zones",
            defaults.Zones.Left.Count == 0 && defaults.Zones.Center.SequenceEqual(["start", "apps"]) &&
            defaults.Zones.Right.SequenceEqual(["weather", "tray", "status", "clock", "deckisland"]));
        check("Replacement Dock defaults avoid optional shell operations",
            !new DeckSettings().DockEnabled && !defaults.WindowsKeys && !defaults.AutoHide &&
            defaults.WindowAnimation == DockWindowAnimation.Off && defaults.Pins is null &&
            defaults.WindowsPins is null);

        defaults.Zones.Center.Add("searchbox");
        defaults.WidgetVariants["weather"] = "hours";
        defaults.UsageWidgetRemaining = true;
        check("Existing Dock settings display used quota by default",
            JsonSerializer.Deserialize<DockReplacementSettings>("{}") is
                { UsageWidgetRemaining: false, UsageWidgetSession: true, UsageWidgetWeekly: true, UsageWidgetResetTime: true,
                    UsageWidgetWarningColors: true, UsageWidgetClick: DockQuotaClick.Usage });
        var fresh = new DockReplacementSettings();
        check("Replacement Dock instances own their mutable defaults",
            fresh.Zones.Center.SequenceEqual(["start", "apps"]) && fresh.WidgetVariants.Count == 0);

        var restored = JsonSerializer.Deserialize<DockReplacementSettings>(JsonSerializer.Serialize(defaults))!;
        check("Replacement Dock settings round trip with their schema version",
            restored.SchemaVersion == DockReplacementSettings.CurrentSchemaVersion &&
            restored.Zones.Center.SequenceEqual(defaults.Zones.Center) && restored.WidgetVariants["weather"] == "hours" && restored.UsageWidgetRemaining);

        check("Dock hover fill is inset, and only a thin ring round a card that nearly fills the bar",
            DockReplacementLayout.StateInset(44, 24) == (4, 4) && DockReplacementLayout.StateInset(44, 38) == (6, 1) && DockReplacementLayout.StateInset(32, 32) == (6, 0));
        check("Dock expanded pages take their own opacity, or the bar's when asked",
            DockReplacementAppearance.WidgetOpacity(new(), DockBarGlass.Off, true) == 1
            && DockReplacementAppearance.WidgetOpacity(new() { WidgetOpacity = 40, Transparency = 25 }, DockBarGlass.Off, true) == 0.4
            && DockReplacementAppearance.WidgetOpacity(new() { WidgetOpacity = 40, Transparency = 25, WidgetOpacityFollowsBar = true }, DockBarGlass.Off, true) == 0.75);
        check("Replacement Dock keeps applications centered with room on both sides",
            DockReplacementLayout.CenterStart(1200, 0, 160, 300) == 520);
        check("Replacement Dock moves the center clear of a wide right zone",
            DockReplacementLayout.CenterStart(550, 0, 160, 300) == 90);
        check("Replacement Dock moves the center clear of a wide left zone",
            DockReplacementLayout.CenterStart(550, 300, 160, 0) == 300);
        check("Replacement Dock keeps zone order when combined widths exceed the row",
            DockReplacementLayout.CenterStart(350, 100, 160, 300) == 100);
        check("Replacement Dock limits icon height without changing the configured size",
            DockReplacementLayout.FitIcon(44, 24) == 24 && DockReplacementLayout.FitIcon(32, 40) == 20);
        check("Replacement Dock shape controls gaps and corners",
            DockReplacementLayout.EdgeGap(DockBarShape.Docked) == 0 &&
            DockReplacementLayout.SideGap(DockBarShape.Docked) == 0 &&
            DockReplacementLayout.CornerRadius(DockBarShape.Docked, 44) == 0 &&
            DockReplacementLayout.EdgeGap(DockBarShape.Floating) == 4 &&
            DockReplacementLayout.SideGap(DockBarShape.Floating) == 4 &&
            DockReplacementLayout.CornerRadius(DockBarShape.Floating, 44) == 12 &&
            DockReplacementLayout.EdgeGap(DockBarShape.Capsule) == 4 &&
            DockReplacementLayout.SideGap(DockBarShape.Capsule) == 0 &&
            DockReplacementLayout.CornerRadius(DockBarShape.Capsule, 44) == 22 &&
            DockReplacementLayout.SideGap(DockBarShape.Tiles) == 4 &&
            DockReplacementLayout.CornerRadius(DockBarShape.Tiles, 44) == 12);
        check("Replacement Dock scales widgets independently within icon and height limits",
            DockReplacementLayout.WidgetFactor(44, 24, 75) == 0.75 &&
            DockReplacementLayout.WidgetFactor(44, 24, 100) == 1 &&
            DockReplacementLayout.WidgetFactor(44, 24, 125) == 1.25 &&
            DockReplacementLayout.WidgetFactor(32, 40, 125) == 20 / 24.0 &&
            DockReplacementLayout.WidgetFactor(44, 16, 75) == 16 / 24.0);
        check("Replacement Dock chooses opaque or standard glass when required",
            DockReplacementAppearance.EffectiveGlass(DockBarGlass.LiquidGlassPlus, false, true) == DockBarGlass.Off &&
            DockReplacementAppearance.EffectiveGlass(DockBarGlass.LiquidGlassPlus, true, false) == DockBarGlass.Glass &&
            DockReplacementAppearance.EffectiveGlass(DockBarGlass.LiquidGlassPlus, true, true) == DockBarGlass.LiquidGlassPlus);
        check("Replacement Dock fades only the surface and darkens glass over bright backdrops",
            DockReplacementAppearance.SurfaceOpacity(DockBarGlass.Off, 100, true) == 0 &&
            DockReplacementAppearance.SurfaceOpacity(DockBarGlass.Off, 100, false) == 1 &&
            DockReplacementAppearance.SurfaceOpacity(DockBarGlass.Glass, 100, true) > 0 &&
            DockReplacementAppearance.SurfaceOpacity(DockBarGlass.LiquidGlassPlus, 50, true, 1) >
            DockReplacementAppearance.SurfaceOpacity(DockBarGlass.LiquidGlassPlus, 50, true, 0));
        check("Replacement Dock keeps active marks wider in all three styles",
            Enum.GetValues<DockIndicator>().All(style =>
                DockReplacementAppearance.AppMark(style, true).Width > DockReplacementAppearance.AppMark(style, false).Width));
        CheckItems(check);
        CheckPins(check);
        CheckFiles(check);
    }

    private static void CheckPins(Action<string, bool> check)
    {
        DockPin a = new("a.exe", "A"), b = new("b.exe", "B"), c = new("c.exe", "C");
        var settings = new DockReplacementSettings { WindowsPins = [a, b] };
        check("Dock pinned apps follow Windows until a list of their own is saved",
            DockReplacementPins.Shown(settings).SequenceEqual([a, b]) &&
            DockReplacementPins.Shown(new DockReplacementSettings { Pins = [], WindowsPins = [a] }).Count == 0);
        List<DockPin> pins = [a, b, c];
        check("Dock pinned apps step up and down and stop at the ends",
            DockReplacementPins.Step(pins, b, -1).SequenceEqual([b, a, c]) && DockReplacementPins.Step(pins, b, 1).SequenceEqual([a, c, b]) &&
            DockReplacementPins.Step(pins, a, -1).SequenceEqual(pins) && DockReplacementPins.Step(pins, c, 1).SequenceEqual(pins));
        check("Dock pinned apps drop before a row or at the end and are removed",
            DockReplacementPins.MoveBefore(pins, c, a).SequenceEqual([c, a, b]) && DockReplacementPins.MoveBefore(pins, a, null).SequenceEqual([b, c, a]) &&
            DockReplacementPins.Remove(pins, b).SequenceEqual([a, c]) && pins.Count == 3);
    }

    private static void CheckItems(Action<string, bool> check)
    {
        var zones = new DockReplacementSettings().Zones;
        var added = DockReplacementItems.Add(zones, "timer", DockZone.Right);
        check("Dock items are added before the DeckIsland menu",
            added.Right.SequenceEqual(["weather", "tray", "status", "clock", "timer", "deckisland"]) && zones.Right.Count == 5);
        check("Dock Windows Search goes right after Start",
            DockReplacementItems.Add(zones, "sys:search", DockZone.Center).Center.SequenceEqual(["start", "sys:search", "apps"]));
        check("Dock items already on the bar are not added twice",
            ReferenceEquals(DockReplacementItems.Add(added, "timer", DockZone.Left), added));
        check("Dock Start and apps cannot be removed",
            ReferenceEquals(DockReplacementItems.Remove(zones, "start"), zones) &&
            !DockReplacementItems.Remove(zones, "weather").Right.Contains("weather"));
        var withoutStatus = DockReplacementItems.Remove(zones, "status");
        check("Dock status demand follows removal and re-add in another zone",
            DockReplacementItems.OnBar(zones, "status") &&
            !DockReplacementItems.OnBar(withoutStatus, "status") &&
            DockReplacementItems.OnBar(DockReplacementItems.Add(withoutStatus, "status", DockZone.Left), "status"));
        var stepped = DockReplacementItems.Step(zones, "tray", -1);
        check("Dock items step up and down within their zone and stop at the ends",
            stepped.Right.SequenceEqual(["tray", "weather", "status", "clock", "deckisland"]) &&
            DockReplacementItems.Step(zones, "status", 1).Right.SequenceEqual(["weather", "tray", "clock", "status", "deckisland"]) &&
            ReferenceEquals(DockReplacementItems.Step(zones, "weather", -1), zones) &&
            ReferenceEquals(DockReplacementItems.Step(zones, "deckisland", 1), zones));
        var moved = DockReplacementItems.MoveTo(zones, "weather", DockZone.Left);
        check("Dock zone menu moves items between zones",
            moved.Left.SequenceEqual(["weather"]) && !moved.Right.Contains("weather") &&
            DockReplacementItems.MoveTo(zones, "start", DockZone.Right).Right[^1] == "start");
        var dropped = DockReplacementItems.MoveBefore(zones, "clock", DockZone.Center, "apps");
        check("Dock drag and drop inserts before the target row across zones",
            dropped.Center.SequenceEqual(["start", "clock", "apps"]) && !dropped.Right.Contains("clock") &&
            ReferenceEquals(DockReplacementItems.MoveBefore(zones, "tray", DockZone.Right, "status"), zones));
        check("Dock add menus offer only items off the bar",
            !DockReplacementItems.AddableWidgets(zones).Contains("weather") && DockReplacementItems.AddableWidgets(zones).Contains("timer") &&
            DockReplacementItems.AddableWidgets(DockReplacementItems.Remove(zones, "tray")).Contains("tray") &&
            !DockReplacementItems.AddableTools(DockReplacementItems.Add(zones, "tool:vault", DockZone.Left)).Contains("tool:vault") &&
            DockReplacementItems.AddableWindowsButtons(zones).Count == 17);
    }

    private static void CheckFiles(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory("DeckIsland-DockTests-");
        try
        {
            var store = new DockReplacementSettingsStore(folder.FullName);
            var next = store.Load();
            next.Pins = [new DockPin("Example.exe", "Example")];
            next.Shape = DockBarShape.Capsule;
            next.UsageWidgetProvider = ProviderId.Codex;
            next.UsageWidgetSession = false;
            next.UsageWidgetResetTime = false;
            next.UsageWidgetHideIdle = true;
            next.UsageWidgetWarningColors = false;
            next.UsageWidgetWarnAt = 90;
            next.UsageWidgetClick = DockQuotaClick.App;
            next.WidgetSpacing = DockReplacementLayout.MaxWidgetSpacing + 1;
            next.WidgetOpacity = -5;
            next.WidgetOpacityFollowsBar = true;
            store.Save(next);
            check("Replacement Dock settings survive reload",
                store.Load().Shape == DockBarShape.Capsule && store.Load().Pins?.Single().Path == "Example.exe");
            check("Dock quota settings survive reload", store.Load() is
                { UsageWidgetProvider: ProviderId.Codex, UsageWidgetSession: false, UsageWidgetWeekly: true,
                    UsageWidgetResetTime: false, UsageWidgetHideIdle: true, UsageWidgetWarningColors: false,
                    UsageWidgetWarnAt: 90, UsageWidgetClick: DockQuotaClick.App });
            check("Dock widget spacing defaults to the item gap and loads held to its limits",
                new DockReplacementSettings().WidgetSpacing == DockReplacementLayout.ItemGap && store.Load().WidgetSpacing == DockReplacementLayout.MaxWidgetSpacing);
            check("Dock widget opacity survives reload, held to its limits", store.Load() is { WidgetOpacity: 0, WidgetOpacityFollowsBar: true });
            next.PanelSizes = new() { ["note"] = new(520, 300), ["todo"] = new(-1, 300), ["shelf"] = null! };
            store.Save(next);
            check("Dock panel sizes survive reload without the unusable ones", store.Load().PanelSizes is { Count: 1 } sizes && sizes["note"] == new DockPanelSize(520, 300));
            File.WriteAllText(store.FilePath, """{"SchemaVersion":1,"PanelSizes":null}""");
            check("Dock settings without panel sizes load", store.Load().PanelSizes.Count == 0);
            store.Save(next);
            // A file saved before Import was removed still loads; its imported layouts are simply not read.
            File.WriteAllText(store.FilePath, File.ReadAllText(store.FilePath).Replace("\"Folders\"", "\"ImportedProfiles\": [], \"Folders\""));
            check("Replacement Dock reads a file that still lists imported layouts", store.Load().Shape == DockBarShape.Capsule);
            const string newer = """{"SchemaVersion":42}""";
            File.WriteAllText(store.FilePath, newer);
            bool blocked = false;
            try { store.Save(new DockReplacementSettings()); }
            catch (JsonException) { blocked = true; }
            check("Replacement Dock leaves a newer configuration intact", blocked && File.ReadAllText(store.FilePath) == newer);
        }
        finally { folder.Delete(recursive: true); }
    }
}
