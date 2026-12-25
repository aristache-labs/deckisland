using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// Fitting the bar to its width, after Crest's useAppFit and TaskbarWindow: every item is measured, DockReplacementFit decides, the
// apps narrow or go behind "…", and hidden widgets leave for a button in the first one's place that shows them in a panel.
internal sealed partial class DockReplacementBar
{
    private static readonly (string Name, string Glyph, Color Ink)[] SampleAppFaces =
    [
        ("File Explorer", "", Colors.Gold), ("Terminal", "", Colors.LightGreen), ("Notepad", "", Colors.LightSkyBlue),
        ("Edge", "", Colors.DeepSkyBlue), ("Mail", "", Colors.CornflowerBlue), ("Photos", "", Colors.Orchid),
        ("Settings", "", Colors.Silver), ("Music", "", Colors.Tomato), ("Calculator", "", Colors.LightGray),
    ];

    private readonly Dictionary<string, FrameworkElement> _made = [];
    private int _appCount;
    private DockFit _fit = null!;

    /// <summary>The fit this bar was drawn with; pass it back as <c>was</c> the next time, so a few pixels never move items in and out.</summary>
    public DockFit Fit => _fit;

    private bool ToolShown(string id) => Application.Current is not App app || DockReplacementTools.Shown(id, app.Settings);

    private FrameworkElement Made(string id)
    {
        if (!_made.TryGetValue(id, out var item)) _made[id] = item = (id == "more" ? MoreButton() : SampleItem(id)) ?? new Border();
        return item;
    }

    private static DockFitGives GivesOf(string id) =>
        DockReplacementItems.Widgets.Contains(id) || id.StartsWith("tool:", StringComparison.Ordinal) || id.StartsWith("sys:", StringComparison.Ordinal)
            ? DockFitGives.Widget : DockFitGives.None;

    private double CompactWidth => Math.Round(_icon * 5 / 6.0) + 10;
    private double MoreWidth => _tiles ? _icon + 16 : Math.Round(_icon * 2 / 3.0) + 16;

    private DockFit FitBar(DockReplacementSettings s, double width, int sideGap, DockFit? was)
    {
        var zones = s.Zones;
        DockZone? apps = zones.Left.Contains("apps") ? DockZone.Left : zones.Center.Contains("apps") ? DockZone.Center : zones.Right.Contains("apps") ? DockZone.Right : null;
        // Not laid out yet: everything at full size, until the desktop's first size arrives and draws the bar again.
        if (width <= 0) return new DockFit(DockFitMode.Full, apps is null ? 0 : _appCount, false, [], false, 0);
        List<DockFitEntry> Entries(IEnumerable<string> ids) => ids.Where(id => id != "apps" && DockReplacementItems.ShowsOn(id, _primary, s.ClockOnAllBars, s.OtherWidgets != DockOtherWidgets.None) && ToolShown(id)).Select(id =>
        {
            var item = Made(id);
            item.Measure(new Size(double.PositiveInfinity, Height));
            return new DockFitEntry(id, item.DesiredSize.Width, GivesOf(id));
        }).ToList();
        // shortcut: the tray is its ^ alone until Step 19 brings its kept icons, so nothing goes back behind it yet.
        var measure = new DockFitMeasure(width - 2 * sideGap - 2 * DockReplacementLayout.BarPadding, s.WidgetSpacing,
            s.Shape == DockBarShape.Capsule, apps, Entries(zones.Left), Entries(zones.Center), Entries(zones.Right),
            _appCount, _icon + 16, CompactWidth, WindowSplit(s), MoreWidth);
        return DockReplacementFit.Fit(measure, was);
    }

    // "When full" and "Never": how many window buttons there would be, how many titled, their width range.
    private DockFitSplit? WindowSplit(DockReplacementSettings s)
    {
        if (_perWindow is not { } split) return null;
        var (min, max) = DockReplacementApps.LabelSpan(_icon);
        return new DockFitSplit(split.Count, split.Count(a => a.Title is not null), min, max, s.Combine == DockAppCombining.Never);
    }

    // The zone as drawn: hidden widgets gone, the button that shows them in the first one's place.
    private IEnumerable<string> Shown(IEnumerable<string> ids) => ids
        .Where(id => DockReplacementItems.ShowsOn(id, _primary, _settings.ClockOnAllBars, _settings.OtherWidgets != DockOtherWidgets.None) && ToolShown(id))
        .Select(id => _fit.Hide.Count > 0 && id == _fit.Hide[0] ? "more" : id)
        .Where(id => !_fit.Hide.Contains(id));

    private FrameworkElement MoreButton()
    {
        var face = Slot(Loc.T($"另外 {_fit.Hide.Count} 项", $"{_fit.Hide.Count} more items"), Glyph("", _icon * 0.6), width: (int)MoreWidth);
        // The hidden ones in the bar's order, as Crest's widgets panel.
        var order = _settings.Zones.Left.Concat(_settings.Zones.Center).Concat(_settings.Zones.Right).Where(_fit.Hide.Contains).ToList();
        return WithPanel(face, "more", () => order.Select(Made), PanelLayout.Rows);
    }

    private FrameworkElement SampleApps()
    {
        bool full = _fit.Mode is DockFitMode.Full or DockFitMode.Labels;
        int width = (int)(full ? _icon + 16 : CompactWidth);
        double icon = full ? _icon : Math.Round(_icon * 5 / 6.0);
        List<string> keys;
        List<string> kept;
        Func<string, double, int?, FrameworkElement> make;
        if (_realApps is { } combined)
        {
            // One button per window while the fit says so ("When full" with room, "Never" always).
            var real = _fit.Split && _perWindow is { } split ? split : combined;
            Laid = real;
            keys = real.Select(a => a.App.Key).ToList();
            // The app in front and those asking for attention keep their places.
            kept = real.Where(a => a.App.Active).Concat(real.Where(a => a.Flashing)).Select(a => a.App.Key).ToList();
            make = (key, size, w) => RealApp(real.First(a => a.App.Key == key), size, w, _fit.Mode == DockFitMode.Labels && w is not null ? _fit.Label : null);
        }
        else
        {
            keys = Enumerable.Range(0, _appCount).Select(i => i.ToString()).ToList();
            kept = _appCount > 2 ? ["2"] : [];
            make = (key, size, w) =>
            {
                int i = int.Parse(key);
                var face = SampleAppFaces[i % SampleAppFaces.Length];
                return Slot(i < SampleAppFaces.Length ? face.Name : $"{face.Name} {i / SampleAppFaces.Length + 1}",
                    Glyph(face.Glyph, size, new SolidColorBrush(face.Ink)), width: w, open: i % 3 != 0, active: i == 2, plate: w is not null);
            };
        }
        var (shown, hidden) = DockReplacementFit.SplitApps(keys, _fit.Mode == DockFitMode.Overflow ? _fit.Visible : keys.Count, kept);
        var apps = new StackPanel { Orientation = Orientation.Horizontal };
        _appsRow = apps;
        foreach (var key in shown) apps.Children.Add(make(key, icon, width));
        if (hidden.Count > 0)
        {
            var more = Slot(Loc.T($"另外 {hidden.Count} 个应用", $"{hidden.Count} more apps"), Text("…", _icon * 0.67), width: width, plate: true);
            apps.Children.Add(WithPanel(more, "apps", () => hidden.Select(k => make(k, _icon, null)), PanelLayout.Grid));
        }
        if (_tiles)
            for (int i = 1; i < apps.Children.Count; i++)
                ((FrameworkElement)apps.Children[i]).Margin = new Thickness(DockReplacementLayout.ItemGap, 0, 0, 0);
        Magnify(apps, width + (_tiles ? DockReplacementLayout.ItemGap : 0));
        PressAndLift(apps);
        return apps;
    }

    private enum PanelLayout { Grid, Rows }

    // A panel's page is the theme's, whatever the bar is: with Liquid Glass + or the Island background the bar itself is black.
    private Color PanelTint => _highContrast ? SystemColors.WindowColor : PanelTheme.ColorOf("surface");
    private Brush PanelInk => _highContrast ? SystemColors.WindowTextBrush : Frozen(PanelTheme.ColorOf("textPrimary"));
    private Brush PanelFill(double opacity) { var b = PanelInk.CloneCurrentValue(); b.Opacity = opacity; b.Freeze(); return b; }
    private double PanelOpacity => DockReplacementAppearance.WidgetOpacity(_settings, _glass, _transparencyAllowed);

    // Behind the bar's own items in a panel (folders, hidden widgets, tray icons), which are drawn for the bar: its colour, solid
    // (the panel multiplies an underlay's opacity by its own), or nothing where the panel has it already.
    private Border? BarBehind() => _tint == PanelTint ? null
        : new() { Background = Frozen(_tint), Opacity = 1 / Math.Max(0.01, _highContrast ? 1 : PanelOpacity) };

    private DockBarPanel? _panel;
    /// <summary>The bar's one floating panel (Step 18); Esc in it gives the keyboard back as Esc on the bar does.</summary>
    internal DockBarPanel Panel
    {
        get
        {
            if (_panel is not null) return _panel;
            _panel = new DockBarPanel(this, _settings.Edge == DockEdge.Top, _highContrast, PanelTint, PanelOpacity, () => KeysDone?.Invoke(), () => _settings.PanelGlide)
            {
                SavedSize = key => _settings.PanelSizes.GetValueOrDefault(key), KeepSize = (key, size) => Host.DockReplacement.KeepPanelSize(key, size),
            };
            // The bar drawn again (or closed) takes its panel with it.
            Unloaded += (_, _) => _panel.CloseNow();
            return _panel;
        }
    }

    // A button that opens the bar's panel with `items`: an app grid (a folder, with its name over it, or the apps past the bar's room,
    // Crest's FOLDER_SIZE) or hidden items in rows as the bar has them (WIDGETS_SIZE).
    private FrameworkElement WithPanel(FrameworkElement face, string key, Func<IEnumerable<FrameworkElement>> items, PanelLayout layout, string? title = null)
    {
        var button = face as Button ?? ((Panel)face).Children.OfType<Button>().Single();
        button.Click += (_, _) =>
        {
            var made = items().ToList();
            foreach (var item in made) (item.Parent as Panel)?.Children.Remove(item);
            var (content, size) = layout == PanelLayout.Grid ? AppGrid(made, title) : ItemRows(made);
            Panel.Toggle(key, button, size, () => content, focus: button.IsKeyboardFocused, underlay: BarBehind());
        };
        return face;
    }

    private (FrameworkElement, (double, double)) AppGrid(List<FrameworkElement> made, string? title)
    {
        int cols = DockReplacementPanels.FolderCols(made.Count);
        var grid = new UniformGrid { Columns = cols, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        foreach (var item in made) { item.Width = item.Height = _icon + 16; grid.Children.Add(item); }
        var size = DockReplacementPanels.FolderSize(_icon, made.Count);
        if (title is null) return (grid, (size.W, size.H - 36));
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = _ink, Height = 36, Padding = new Thickness(4, 6, 4, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        stack.Children.Add(grid);
        return (stack, size);
    }

    private (FrameworkElement, (double, double)) ItemRows(List<FrameworkElement> made)
    {
        double gap = _settings.WidgetSpacing;
        var widths = made.Select(e => { e.Measure(new Size(double.PositiveInfinity, Height)); return Math.Ceiling(e.DesiredSize.Width); }).ToList();
        var rows = new StackPanel();
        var at = DockReplacementPanels.Rows(widths, gap);
        for (int i = 0; i < made.Count; i++)
        {
            if (i == 0 || at[i] != at[i - 1])
                rows.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Height = Height, Margin = new Thickness(0, i == 0 ? 0 : gap, 0, 0) });
            var row = (StackPanel)rows.Children[^1];
            made[i].Margin = new Thickness(row.Children.Count > 0 ? gap : 0, 0, 0, 0);
            row.Children.Add(made[i]);
        }
        return (rows, DockReplacementPanels.WidgetsSize(widths, Height, gap));
    }
}
