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
        List<DockFitEntry> Entries(IEnumerable<string> ids) => ids.Where(id => id != "apps" && DockReplacementItems.ShowsOn(id, _primary, s.ClockOnAllBars)).Select(id =>
        {
            var item = Made(id);
            item.Measure(new Size(double.PositiveInfinity, Height));
            return new DockFitEntry(id, item.DesiredSize.Width, GivesOf(id));
        }).ToList();
        // shortcut: the tray is its ^ alone until Step 19 brings its kept icons, so nothing goes back behind it yet.
        var measure = new DockFitMeasure(width - 2 * sideGap - 2 * DockReplacementLayout.BarPadding, DockReplacementLayout.ItemGap,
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
        .Where(id => DockReplacementItems.ShowsOn(id, _primary, _settings.ClockOnAllBars))
        .Select(id => _fit.Hide.Count > 0 && id == _fit.Hide[0] ? "more" : id)
        .Where(id => !_fit.Hide.Contains(id));

    private FrameworkElement MoreButton()
    {
        var face = Slot(Loc.T($"另外 {_fit.Hide.Count} 项", $"{_fit.Hide.Count} more items"), Glyph("", _icon * 0.6), width: (int)MoreWidth);
        // The hidden ones in the bar's order, as Crest's widgets panel.
        var order = _settings.Zones.Left.Concat(_settings.Zones.Center).Concat(_settings.Zones.Right).Where(_fit.Hide.Contains).ToList();
        return WithPanel(face, () => order.Select(Made));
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
                    Glyph(face.Glyph, size, new SolidColorBrush(face.Ink)), width: w, open: i % 3 != 0, active: i == 2);
            };
        }
        var (shown, hidden) = DockReplacementFit.SplitApps(keys, _fit.Mode == DockFitMode.Overflow ? _fit.Visible : keys.Count, kept);
        var apps = new StackPanel { Orientation = Orientation.Horizontal };
        _appsRow = apps;
        foreach (var key in shown) apps.Children.Add(make(key, icon, width));
        if (hidden.Count > 0)
        {
            var more = Slot(Loc.T($"另外 {hidden.Count} 个应用", $"{hidden.Count} more apps"), Text("…", _icon * 0.67), width: width);
            apps.Children.Add(WithPanel(more, () => hidden.Select(k => make(k, _icon, null))));
        }
        if (_tiles)
            for (int i = 1; i < apps.Children.Count; i++)
                ((FrameworkElement)apps.Children[i]).Margin = new Thickness(DockReplacementLayout.ItemGap, 0, 0, 0);
        Magnify(apps, width + (_tiles ? DockReplacementLayout.ItemGap : 0));
        return apps;
    }

    // A button that opens a panel over the bar with `items` in a row; outside clicks and Esc close it.
    private FrameworkElement WithPanel(FrameworkElement face, Func<IEnumerable<FrameworkElement>> items)
    {
        var button = face as Button ?? ((Panel)face).Children.OfType<Button>().Single();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        bool top = _settings.Edge == DockEdge.Top;
        var panel = new Popup
        {
            PlacementTarget = button, Placement = top ? PlacementMode.Bottom : PlacementMode.Top, VerticalOffset = top ? 8 : -8,
            StaysOpen = false, AllowsTransparency = true,
            Child = new Border
            {
                Background = _highContrast ? SystemColors.WindowBrush : new SolidColorBrush(Color.FromArgb(0xF2, 0x1C, 0x1C, 0x1E)),
                BorderBrush = _highContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(6), Child = row,
            },
        };
        button.Click += (_, _) =>
        {
            if (panel.IsOpen) { panel.IsOpen = false; return; }
            row.Children.Clear();
            foreach (var item in items())
            {
                (item.Parent as Panel)?.Children.Remove(item);
                item.Margin = new Thickness(row.Children.Count > 0 ? DockReplacementLayout.ItemGap : 0, 0, 0, 0);
                row.Children.Add(item);
            }
            panel.IsOpen = true;
        };
        return face;
    }
}
