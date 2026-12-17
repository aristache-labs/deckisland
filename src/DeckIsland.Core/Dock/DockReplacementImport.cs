namespace DeckIsland.Core;

public static class DockReplacementImport
{
    public static (int Pins, int Profiles, int SkippedWidgets) Import(DockReplacementSettings target, DockSettings legacy)
    {
        int pins = 0, profiles = 0, skipped = 0;
        if (legacy.Pins is { Count: > 0 })
        {
            target.Pins ??= [];
            var paths = target.Pins.Select(pin => pin.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var pin in legacy.Pins)
            {
                if (!paths.Add(pin.Path)) continue;
                target.Pins.Add(pin);
                pins++;
            }
        }

        foreach (var profile in legacy.Profiles)
        {
            if (target.ImportedProfiles.Any(existing => existing.Id == profile.Id)) continue;
            var zones = new DockZones([], ["start", "apps"], ["tray", "status", "clock", "deckisland"]);
            Dictionary<string, string> variants = [];
            var ids = new HashSet<string>(zones.Right, StringComparer.Ordinal);
            foreach (var widget in profile.Widgets)
            {
                var (id, variant) = Map(widget.Kind);
                if (id is null)
                {
                    skipped++;
                    continue;
                }

                if (ids.Add(id))
                {
                    if (widget.Placement == DockWidgetPlacement.BeforeStart) zones.Left.Add(id);
                    else if (widget.Placement == DockWidgetPlacement.MainBar) zones.Center.Add(id);
                    else zones.Right.Insert(zones.Right.IndexOf("clock"), id);
                }
                if (variant is not null) variants.TryAdd(id, variant);
            }
            target.ImportedProfiles.Add(new(profile.Id, profile.Name, zones, variants));
            profiles++;
        }
        return (pins, profiles, skipped);
    }

    public static void ApplyProfile(DockReplacementSettings target, DockImportedProfile profile)
    {
        target.Zones = new([.. profile.Zones.Left], [.. profile.Zones.Center], [.. profile.Zones.Right]);
        target.WidgetVariants = new(profile.Variants);
    }

    private static (string? Id, string? Variant) Map(DockWidgetKind kind) => kind switch
    {
        DockWidgetKind.Cpu or DockWidgetKind.Memory => ("readings", null),
        DockWidgetKind.Network => ("readings", "net"),
        DockWidgetKind.Battery => ("battery", null),
        DockWidgetKind.Storage => ("disk", null),
        DockWidgetKind.Volume or DockWidgetKind.QuickToggles => ("status", null),
        DockWidgetKind.AiUsage or DockWidgetKind.AiRing => ("rings", null),
        DockWidgetKind.NextEvent or DockWidgetKind.Calendar => ("calendar", null),
        DockWidgetKind.NowPlaying => ("title", null),
        DockWidgetKind.Search => ("sys:searchbox", null),
        DockWidgetKind.Tray => ("tray", null),
        DockWidgetKind.Weather or DockWidgetKind.WeatherStatus => ("weather", null),
        DockWidgetKind.WeatherDetails => ("weather", "details"),
        DockWidgetKind.TodayForecast or DockWidgetKind.SevenDays => ("weather", "forecast"),
        DockWidgetKind.HourlyWeather => ("weather", "hours"),
        DockWidgetKind.SunriseSunset => ("weather", "sun"),
        DockWidgetKind.Clock => ("clock", null),
        DockWidgetKind.AnalogClock => ("clock", "analog"),
        DockWidgetKind.FlipClock => ("clock", "flip"),
        DockWidgetKind.SegmentClock => ("clock", "segment"),
        DockWidgetKind.ClockWeather => ("clock", "weather"),
        DockWidgetKind.WorldClocks or DockWidgetKind.WorldTime => ("world", null),
        DockWidgetKind.Today or DockWidgetKind.Date or DockWidgetKind.DayNumber => ("date", null),
        DockWidgetKind.ScreenTime => ("screentime", null),
        DockWidgetKind.TopCpu => ("processes", "cpu"),
        DockWidgetKind.TopRam => ("processes", "ram"),
        DockWidgetKind.Temperature => ("temps", null),
        DockWidgetKind.DayProgress => ("progress", "day"),
        DockWidgetKind.MonthProgress => ("progress", "month"),
        DockWidgetKind.YearProgress => ("progress", "year"),
        DockWidgetKind.ShowDesktop => ("sys:desktop", null),
        DockWidgetKind.DayTimeline => ("timeline", null),
        _ => (null, null),
    };
}
