using System.Text.Json;
using DeckIsland.Core;

internal static class DockReplacementSettingsTests
{
    public static void Run(Action<string, bool> check)
    {
        var defaults = new DockReplacementSettings();
        check("Replacement Dock uses the Crest default geometry",
            defaults.Edge == DockEdge.Bottom && defaults.Shape == DockBarShape.Floating &&
            defaults.Height == 44 && defaults.IconSize == 24 && defaults.WidgetScale == 100 &&
            defaults.Background == DockBarBackground.Island && defaults.Transparency == 0 &&
            defaults.Glass == DockBarGlass.Off && !defaults.KeepRoom);
        check("Replacement Dock orders the default zones",
            defaults.Zones.Left.Count == 0 && defaults.Zones.Center.SequenceEqual(["start", "apps"]) &&
            defaults.Zones.Right.SequenceEqual(["weather", "tray", "status", "clock", "deckisland"]));
        check("Replacement Dock defaults avoid optional shell operations",
            !new DeckSettings().DockEnabled && !defaults.WindowsKeys && !defaults.AutoHide &&
            defaults.WindowAnimation == DockWindowAnimation.Off && defaults.Pins is null &&
            defaults.WindowsPins is null);

        defaults.Zones.Center.Add("searchbox");
        defaults.WidgetVariants["weather"] = "hours";
        var fresh = new DockReplacementSettings();
        check("Replacement Dock instances own their mutable defaults",
            fresh.Zones.Center.SequenceEqual(["start", "apps"]) && fresh.WidgetVariants.Count == 0);

        var restored = JsonSerializer.Deserialize<DockReplacementSettings>(JsonSerializer.Serialize(defaults))!;
        check("Replacement Dock settings round trip with their schema version",
            restored.SchemaVersion == DockReplacementSettings.CurrentSchemaVersion &&
            restored.Zones.Center.SequenceEqual(defaults.Zones.Center) && restored.WidgetVariants["weather"] == "hours");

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
        CheckFiles(check);
    }

    private static void CheckFiles(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory("DeckIsland-DockTests-");
        try
        {
            var oldStore = new DockSettingsStore(folder.FullName);
            oldStore.Save(new DockSettings
            {
                Pins = [new DockPin("Example.exe", "Example")],
                Profiles = [new DockProfile("main", "Main", [
                    new DockWidget("weather", DockWidgetKind.HourlyWeather, Placement: DockWidgetPlacement.BeforeStart)])],
            });
            string original = File.ReadAllText(oldStore.FilePath);
            var store = new DockReplacementSettingsStore(folder.FullName);
            var next = store.Load();
            var first = DockReplacementImport.Import(next, oldStore.Load());
            var again = DockReplacementImport.Import(next, oldStore.Load());
            check("Replacement Dock import deduplicates pins and profiles and leaves the active zones alone",
                first == (1, 1, 0) && again == (0, 0, 0) && next.Zones.Left.Count == 0);
            DockReplacementImport.ApplyProfile(next, next.ImportedProfiles.Single());
            check("Imported layouts map supported widgets and are copied when applied",
                next.Zones.Left.SequenceEqual(["weather"]) && next.WidgetVariants["weather"] == "hours" &&
                !ReferenceEquals(next.Zones.Left, next.ImportedProfiles.Single().Zones.Left));
            next.Shape = DockBarShape.Capsule;
            store.Save(next);
            check("Replacement Dock settings survive reload and preserve dock.json",
                store.Load().Shape == DockBarShape.Capsule && store.Load().Pins?.Single().Path == "Example.exe" &&
                File.ReadAllText(oldStore.FilePath) == original);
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
