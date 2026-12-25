namespace DeckIsland.Core;

public enum DockBarShape { Docked, Floating, Capsule, Tiles }
public enum DockHideMotion { Slide, Fade }
public enum DockMagnifyFeel { Snappy, Smooth, Bouncy }
public enum DockWindowAnimation { Off, Genie }
public enum DockBarBackground { Island, Theme }
public enum DockBarGlass { Off, Glass, LiquidGlassPlus }
public enum DockAppCombining { Always, WhenFull, Never }
public enum DockMiddleClick { NewInstance, Close, None }
// The widgets of the other screens' bars: none, the main bar's, or a list of their own.
public enum DockOtherWidgets { None, Same, Different }
public enum DockAppsOn { OwnMonitor, MainAndOwnMonitor, AllMonitors }
public enum DockStatusStyle { Apple, Windows, Icons, Cells }
public enum DockStartIcon { Windows, DeckIsland, Dots, Rocket, Sparkle, Star }
public enum DockEmptySpaceAction { None, ShowDesktop, TaskManager }

public sealed record DockPanelSize(double W, double H);
public sealed record DockZones(List<string> Left, List<string> Center, List<string> Right);
public sealed record DockStatusIcons(DockStatusStyle Network, DockStatusStyle Sound, DockStatusStyle Battery);
// A folder on the bar: its apps by pin path, in the folder's order; the apps stay in Pins, which a folder only names (Crest's folderModel).
public sealed record DockAppFolder(string Id, string Name, List<string> Apps);

public enum DockQuotaClick { Usage, App, Nothing }

// The Dock's settings (dock-replacement.json); DeckSettings.DockEnabled is the master switch.
public sealed class DockReplacementSettings
{
    public const int CurrentSchemaVersion = 1;
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public DockEdge Edge { get; set; } = DockEdge.Bottom;
    public DockBarShape Shape { get; set; } = DockBarShape.Floating;
    public int Height { get; set; } = 44;
    public int IconSize { get; set; } = 24;
    public int WidgetScale { get; set; } = 100;
    /// <summary>The gap between two neighbouring items on the bar; app buttons among themselves keep their own.</summary>
    public int WidgetSpacing { get; set; } = DockReplacementLayout.ItemGap;
    /// <summary>How solid the background of the widgets' expanded pages is, in percent; <see cref="WidgetOpacityFollowsBar"/> takes the bar's transparency instead.</summary>
    public int WidgetOpacity { get; set; } = 100;
    public bool WidgetOpacityFollowsBar { get; set; }
    /// <summary>Items drag along the bar at any time; off, only while the Settings window is open.</summary>
    public bool DragWithoutSettings { get; set; } = true;
    public DockZones Zones { get; set; } = new([], ["start", "apps"], ["weather", "tray", "status", "clock", "deckisland"]);
    // Temporary, until the legacy Dock is removed (Step 35): with the Dock on, true runs this Dock instead of the legacy one.
    public bool Live { get; set; }
    public bool AutoHide { get; set; }
    public bool AlwaysHide { get; set; }
    public bool AutoHideOnlyOnActiveScreen { get; set; }
    public DockHideMotion HideMotion { get; set; } = DockHideMotion.Slide;
    public DockWindowAnimation WindowAnimation { get; set; } = DockWindowAnimation.Off;
    public bool Magnification { get; set; } = true;
    /// <summary>Another item's panel opened while one is open: the open one fades out and the new one springs in; off, it switches at once.</summary>
    public bool PanelGlide { get; set; } = true;
    /// <summary>Magnification: the icon under the pointer in percent (Crest's 150), the neighbours on each side that grow with it,
    /// and the spring the icons follow with (Snappy is Crest's).</summary>
    public int MagnifySize { get; set; } = DockReplacementMotion.DefaultMagnifySize;
    public int MagnifyReach { get; set; } = DockReplacementMotion.DefaultMagnifyReach;
    public DockMagnifyFeel MagnifyFeel { get; set; }
    public DockBarBackground Background { get; set; } = DockBarBackground.Island;
    public int Transparency { get; set; }
    public DockBarGlass Glass { get; set; } = DockBarGlass.Off;
    /// <summary>Not used (nor is GlassFps); kept so an older version still finds it.</summary>
    public bool GlassOnIslandToolbar { get; set; }
    public int GlassRefraction { get; set; } = 80;
    public const int DefaultGlassFrost = 40;
    public int GlassFrost { get; set; } = DefaultGlassFrost;
    /// <summary>False in files saved while Frost was no real blur and 0 by default; the store then moves a 0 to the default, once.</summary>
    public bool GlassFrostBlurs { get; set; }
    public int GlassRim { get; set; } = 100;
    public int GlassFps { get; set; } = 10;
    public bool KeepRoom { get; set; }
    public DockStartIcon StartIcon { get; set; } = DockStartIcon.Windows;
    public DockIndicator Indicator { get; set; } = DockIndicator.Dot;
    public DockAppCombining Combine { get; set; } = DockAppCombining.Always;
    public bool WindowCount { get; set; }
    public bool IconBackground { get; set; } = true;
    public bool Flashing { get; set; } = true;
    public DockMiddleClick MiddleClick { get; set; } = DockMiddleClick.NewInstance;
    public bool EndTask { get; set; }
    public bool WheelVolume { get; set; }
    public bool BatteryPercentage { get; set; } = true;
    public DockStatusIcons StatusIcons { get; set; } = new(DockStatusStyle.Apple, DockStatusStyle.Apple, DockStatusStyle.Apple);
    public bool ClockDate { get; set; } = true;
    public bool ClockSeconds { get; set; }
    /// <summary>The Two time zones clock's second city (a WorldClocks name); empty follows the world clocks.</summary>
    public string ClockCity { get; set; } = "";
    public bool ClockOnAllBars { get; set; }
    public DockOtherWidgets OtherWidgets { get; set; }
    // Different: each other monitor's own layout, by its display device. shortcut: Windows can renumber devices when monitors
    // are replugged, so key by the display's target path if layouts are seen to swap.
    public Dictionary<string, DockZones> OtherZones { get; set; } = [];

    /// <summary>The layout of the bar on another monitor with widgets of its own: the saved one, else the main one without its
    /// widgets and tool buttons.</summary>
    public DockZones ZonesFor(string monitor)
    {
        if (OtherZones.TryGetValue(monitor, out var own)) return own;
        List<string> Kept(List<string> ids) => [.. ids.Where(id => DockReplacementItems.ShowsOn(id, false, false))];
        return new(Kept(Zones.Left), Kept(Zones.Center), Kept(Zones.Right));
    }

    /// <summary>What a screen's bar holds now: the main bar's layout for null, else by "Widgets on other taskbars".</summary>
    public DockZones ShownOn(string? monitor)
    {
        if (monitor is null) return Zones;
        if (OtherWidgets == DockOtherWidgets.Different) return ZonesFor(monitor);
        List<string> Kept(List<string> ids) => [.. ids.Where(id => DockReplacementItems.ShowsOn(id, false, ClockOnAllBars, OtherWidgets == DockOtherWidgets.Same))];
        return new(Kept(Zones.Left), Kept(Zones.Center), Kept(Zones.Right));
    }

    /// <summary>Switches the other screens to layouts of their own, each starting from what its bar holds now.</summary>
    public void ArrangeSeparately(IEnumerable<string> monitors)
    {
        var saved = new Dictionary<string, DockZones>(OtherZones);
        foreach (var monitor in monitors) saved.TryAdd(monitor, ShownOn(monitor));
        OtherZones = saved;
        OtherWidgets = DockOtherWidgets.Different;
    }

    /// <summary>Puts an item before `before` (the zone's end for null) on a screen's bar; from another screen's bar it moves.
    /// Start and the apps stay, and Windows' main-only buttons never leave the main screen.</summary>
    public void MoveItem(string? from, string? to, string id, DockZone zone, string? before)
    {
        if (from == to) { SetZones(to is null, to ?? "", DockReplacementItems.MoveBefore(ShownOn(to), id, zone, before)); return; }
        if (!DockReplacementItems.IsRemovable(id) || to is not null && !DockReplacementItems.ShowsOn(id, false, false, true)) return;
        var target = DockReplacementItems.Add(ShownOn(to), id, zone);
        SetZones(to is null, to ?? "", DockReplacementItems.MoveBefore(target, id, zone, before));
        SetZones(from is null, from ?? "", DockReplacementItems.Remove(ShownOn(from), id));
    }

    /// <summary>Saves a layout arranged for a bar: that monitor's own with "Different", else the shared one.</summary>
    public void SetZones(bool primary, string monitor, DockZones zones)
    {
        if (primary || OtherWidgets != DockOtherWidgets.Different) Zones = zones;
        else OtherZones = new(OtherZones) { [monitor] = zones };
    }

    /// <summary>Whether any bar, by these settings, has the item.</summary>
    public bool OnAnyBar(string id) => DockReplacementItems.OnBar(Zones, id)
        || OtherWidgets == DockOtherWidgets.Different && OtherZones.Values.Any(zones => DockReplacementItems.OnBar(zones, id));

    /// <summary>The settings a bar draws with: these, or for another screen's bar with widgets of its own, a copy with its layout.</summary>
    public DockReplacementSettings ForBar(bool primary, string monitor)
    {
        if (primary || OtherWidgets != DockOtherWidgets.Different) return this;
        var copy = (DockReplacementSettings)MemberwiseClone();
        copy.Zones = ZonesFor(monitor);
        return copy;
    }
    public DockDisplays Displays { get; set; } = DockDisplays.All;
    public DockAppsOn AppsOn { get; set; } = DockAppsOn.OwnMonitor;
    public bool AllVirtualDesktops { get; set; }
    public bool WindowsKeys { get; set; }
    public DockEmptySpaceAction EmptySpaceDoubleClick { get; set; } = DockEmptySpaceAction.None;
    public bool SearchGlow { get; set; } = true;
    /// <summary>"Ask AI" in the search (DockAiCommands). Its key is in App.Secrets, never here.</summary>
    public bool SearchAi { get; set; }
    public string SearchAiAddress { get; set; } = "";
    public string SearchAiModel { get; set; } = "";
    /// <summary>The empty search offers to turn it on, until that is dismissed.</summary>
    public bool SearchAiOffer { get; set; } = true;
    public bool UsageWidgetRemaining { get; set; }
    public ProviderId? UsageWidgetProvider { get; set; }
    public bool UsageWidgetSession { get; set; } = true;
    public bool UsageWidgetWeekly { get; set; } = true;
    public bool UsageWidgetResetTime { get; set; } = true;
    public bool UsageWidgetHideIdle { get; set; }
    public bool UsageWidgetWarningColors { get; set; } = true;
    public int UsageWidgetWarnAt { get; set; } = 75;
    public DockQuotaClick UsageWidgetClick { get; set; }
    /// <summary>The Hardware widget's readings, as Crest's: CPU, RAM and GPU on, the network off; at least one stays on.</summary>
    public bool ReadCpu { get; set; } = true;
    public bool ReadRam { get; set; } = true;
    public bool ReadGpu { get; set; } = true;
    public bool ReadNet { get; set; }
    /// <summary>Song title, as Crest's: the text version sings the lyric line while a song plays; the title scrolls without end
    /// (off: three laps, then it rests at its start).</summary>
    public bool TitleLyrics { get; set; }
    public bool TitleLoop { get; set; }
    public List<DockPin>? Pins { get; set; }
    public List<DockPin>? WindowsPins { get; set; }
    public List<DockAppFolder> Folders { get; set; } = [];
    public List<string> TrayShown { get; set; } = [];
    public List<string> TrayHidden { get; set; } = [];
    public Dictionary<string, string> WidgetVariants { get; set; } = [];
    /// <summary>The panels resized by their edges, by panel (DIPs); one not here has its own size.</summary>
    public Dictionary<string, DockPanelSize> PanelSizes { get; set; } = [];
    public string Coin { get; set; } = "BTC";
    public string Stock { get; set; } = "AAPL";
    public string MarketRange { get; set; } = "1d";
    public List<string> UnreadApps { get; set; } = ["5319275a.whatsappdesktop_cv1g1gvanyjgm!app"];
    /// <summary>The GitHub widget's login, and the repository its Overview counts ("owner/name"; empty: all the login's own).</summary>
    public string GithubUser { get; set; } = "";
    public string GithubRepo { get; set; } = "";
}
