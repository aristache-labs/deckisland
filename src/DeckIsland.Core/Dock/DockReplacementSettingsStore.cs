using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeckIsland.Core;

public sealed class DockReplacementSettingsStore(string directory)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string FilePath => Path.Combine(directory, "dock-replacement.json");

    public DockReplacementSettings Load()
    {
        if (!File.Exists(FilePath)) return new();
        return Read();
    }

    public void Save(DockReplacementSettings settings)
    {
        // A newer or unreadable file stays available for recovery.
        if (File.Exists(FilePath)) Read();
        Directory.CreateDirectory(directory);
        settings.GlassFrostBlurs = true;
        string temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        FileSwap.Replace(temporary, FilePath);
    }

    private DockReplacementSettings Read()
    {
        var saved = JsonSerializer.Deserialize<DockReplacementSettings>(File.ReadAllText(FilePath), Options)
            ?? throw new JsonException("Dock settings are empty.");
        if (saved.SchemaVersion != DockReplacementSettings.CurrentSchemaVersion)
            throw new JsonException("This version of DeckIsland cannot read the saved Dock settings.");

        if (!saved.UsageWidgetSession && !saved.UsageWidgetWeekly) saved.UsageWidgetSession = true;
        if (saved.UsageWidgetWarnAt is not (75 or 80 or 90)) saved.UsageWidgetWarnAt = 75;
        saved.Height = Math.Clamp(saved.Height, DockReplacementLayout.MinHeight, DockReplacementLayout.MaxHeight);
        saved.IconSize = Math.Clamp(saved.IconSize, DockReplacementLayout.MinIconSize, DockReplacementLayout.MaxIconSize);
        saved.WidgetScale = Math.Clamp(saved.WidgetScale, DockReplacementLayout.MinWidgetScale, DockReplacementLayout.MaxWidgetScale);
        saved.WidgetSpacing = Math.Clamp(saved.WidgetSpacing, DockReplacementLayout.MinWidgetSpacing, DockReplacementLayout.MaxWidgetSpacing);
        saved.ClockCity ??= "";
        saved.PanelSizes = (saved.PanelSizes ?? []).Where(panel => panel.Value is { W: > 0 and < 10000, H: > 0 and < 10000 }).ToDictionary();
        saved.WidgetOpacity = Math.Clamp(saved.WidgetOpacity, 0, 100);
        saved.Transparency = Math.Clamp(saved.Transparency, 0, 100);
        saved.GlassRefraction = Math.Clamp(saved.GlassRefraction, 0, 200);
        saved.GlassFrost = saved.GlassFrost == 0 && !saved.GlassFrostBlurs ? DockReplacementSettings.DefaultGlassFrost : Math.Clamp(saved.GlassFrost, 0, 200);
        saved.GlassFrostBlurs = true;
        saved.GlassRim = Math.Clamp(saved.GlassRim, 0, 200);
        saved.GlassFps = Math.Clamp(saved.GlassFps, 10, 30);
        if (saved.Zones?.Left is null || saved.Zones.Center is null || saved.Zones.Right is null ||
            saved.WidgetVariants is null || saved.StatusIcons is null)
            throw new JsonException("The saved Dock configuration is incomplete.");
        saved.OtherZones = (saved.OtherZones ?? []).Where(pair => pair.Value is { Left: not null, Center: not null, Right: not null }).ToDictionary();
        CardWidgetToStyle(saved, "screencard", "screentime");
        CardWidgetToStyle(saved, "daycard", "timeline");
        return saved;
    }

    // The two cards were briefly widgets of their own: one left on a bar becomes the widget with its Card style.
    private static void CardWidgetToStyle(DockReplacementSettings saved, string card, string widget)
    {
        if (!DockReplacementItems.OnBar(saved.Zones, card)) return;
        saved.Zones = DockReplacementItems.OnBar(saved.Zones, widget)
            ? DockReplacementItems.Remove(saved.Zones, card)
            : new([.. saved.Zones.Left.Select(Named)], [.. saved.Zones.Center.Select(Named)], [.. saved.Zones.Right.Select(Named)]);
        saved.WidgetVariants = new(saved.WidgetVariants) { [widget] = "card" };
        string Named(string id) => id == card ? widget : id;
    }
}
