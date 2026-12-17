using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// The panel the world time widget opens over the bar, after Crest's Clocks: "Here" and the cities of Settings → Clock with their times and
// how far each is from here, the slider that moves them all ahead or back (Now, or "+10 h 30 min" with a way back), and at the right the
// chosen place's sun and the moon. + adds a city from the list (the same list and the same three places as the settings). The sun
// times are worked out for the weather's place (SunMoon), so they show for Here; a city has the moon and its offset.
internal sealed partial class DockReplacementBar
{
    private const double WorldWidth = 660, WorldHeight = 330, WorldCard = 200, WorldStep = 30, WorldReach = 1440;
    private const int WorldMost = 24;
    private int _worldChosen, _worldShift;
    private bool _worldAdding;
    private string _worldQuery = "";
    private Action? _worldRebuild;

    public void ToggleWorld(FrameworkElement from)
    {
        _worldChosen = 0; _worldShift = 0; _worldAdding = false; _worldQuery = "";
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("world", from, (WorldWidth + chrome, WorldHeight + chrome), WorldView, focus: true);
    }

    private FrameworkElement WorldView()
    {
        var host = new ContentControl { Width = WorldWidth, Height = WorldHeight, IsTabStop = false };
        void Build() => host.Content = WorldBody(PanelTheme.Main);
        var tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        // The times move on; not while a city is being searched for (the box would lose what is typed).
        tick.Tick += (_, _) => { if (!_worldAdding) { if (_worldUpdate is { } update) update(); else Build(); } };
        host.Loaded += (_, _) => { tick.Start(); _worldRebuild = Build; };
        host.Unloaded += (_, _) => { tick.Stop(); _worldRebuild = null; _worldUpdate = null; };
        Build();
        return host;
    }

    private void WorldRefresh() => _worldRebuild?.Invoke();

    // The panel's own cities (DockWorldCities), as many as WorldMost; the island's three are where it starts from.
    private IReadOnlyList<string> DockWorldList => [.. (Host.Settings.DockWorldCities ?? Host.Settings.WorldClocks ?? []).Where(c => c.Length > 0)];

    private void WorldSettings(Action<List<string>> change)
    {
        var edited = Host.Settings.Copy();
        var cities = new List<string>(DockWorldList);
        change(cities);
        edited.DockWorldCities = [.. cities.Distinct().Take(WorldMost)];
        Host.UpdateSettingsFor(Host.Deck!.Profile, edited);
        WorldRefresh();
    }

    // "Europe" for Europe/Bucharest; the offset where the zone has no IANA name here.
    private static string Region(TimeZoneInfo zone) =>
        TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) && iana.Contains('/') ? iana[..iana.IndexOf('/')].Replace('_', ' ') : Offset(zone);

    private FrameworkElement WorldBody(PanelLook look)
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
        root.RowDefinitions.Add(new RowDefinition());
        var title = UI.Centered(Loc.T("时钟", "Clocks"), 15, look.Primary, FontWeights.SemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Left; title.Margin = new Thickness(2, 0, 0, 0);
        root.Children.Add(title);
        int placed = DockWorldList.Count;
        var plus = GithubKey(_worldAdding ? "\uE711" : "\uE710", _worldAdding ? Loc.T("取消", "Cancel") : Loc.T("添加城市", "Add a city"), look, () =>
        {
            if (!_worldAdding && placed >= WorldMost) return;
            _worldAdding = !_worldAdding; _worldQuery = ""; WorldRefresh();
        });
        plus.HorizontalAlignment = HorizontalAlignment.Right;
        plus.Opacity = _worldAdding || placed < WorldMost ? 1 : 0.35;
        root.Children.Add(plus);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(WorldCard) });
        Grid.SetRow(body, 1); root.Children.Add(body);

        var places = new List<(string Name, string Sub, TimeZoneInfo Zone, bool Here)> { (Loc.T("本地", "Here"), Host.CurrentWeather?.Place?.Name ?? TimeZoneInfo.Local.StandardName, TimeZoneInfo.Local, true) };
        foreach (var city in DockWorldList)
            if (WorldClocks.Zone(city) is { } zone) places.Add((city, Region(zone), zone, false));
        _worldChosen = Math.Clamp(_worldChosen, 0, places.Count - 1);

        var left = _worldAdding ? WorldSearch(look) : WorldList(places, look);
        body.Children.Add(left);
        var card = WorldCard_(places[_worldChosen], look);
        Grid.SetColumn(card, 2); body.Children.Add(card);
        return root;
    }

    private static string Offset(TimeZoneInfo zone)
    {
        var o = zone.GetUtcOffset(DateTime.UtcNow);
        return $"UTC{(o < TimeSpan.Zero ? "-" : "+")}{Math.Abs(o.Hours)}{(o.Minutes != 0 ? ":" + Math.Abs(o.Minutes).ToString("00") : "")}";
    }

    // The times move in place (the slider is being dragged, and a rebuild would drop it): every row and the slider's note read _worldShift.
    private Action? _worldUpdate;

    private FrameworkElement WorldList(List<(string Name, string Sub, TimeZoneInfo Zone, bool Here)> places, PanelLook look)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
        var list = new StackPanel();
        var updates = new List<Action>();
        for (int i = 0; i < places.Count; i++)
        {
            var (name, sub, zone, here) = places[i];
            int at = i;
            var row = new Grid { Height = 44 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            var (picture, setPicture) = DockShared.StaticWeatherPicture(20);
            var glyph = new TextBlock { FontFamily = Symbols, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var degrees = UI.Centered("", 10.5, look.Tertiary);
            var sky = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { picture, glyph, degrees } };
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var n = UI.Centered(name, 14, look.Primary, FontWeights.SemiBold); n.HorizontalAlignment = HorizontalAlignment.Left;
            var s2 = UI.Centered(sub, 11.5, look.Tertiary); s2.HorizontalAlignment = HorizontalAlignment.Left; s2.TextTrimming = TextTrimming.CharacterEllipsis;
            names.Children.Add(n); names.Children.Add(s2);
            Grid.SetColumn(names, 1);
            var dayWord = UI.Centered("", 11.5, look.Tertiary); dayWord.HorizontalAlignment = HorizontalAlignment.Left; Grid.SetColumn(dayWord, 2);
            var diff = UI.Centered(here ? "" : WorldDiff(zone), 11.5, look.Tertiary); diff.HorizontalAlignment = HorizontalAlignment.Right; diff.Margin = new Thickness(0, 0, 8, 0); Grid.SetColumn(diff, 3);
            var time = UI.Centered("", 16, look.Primary, FontWeights.SemiBold); time.HorizontalAlignment = HorizontalAlignment.Right; time.Margin = new Thickness(0, 0, 8, 0); Grid.SetColumn(time, 4);
            row.Children.Add(sky); row.Children.Add(names); row.Children.Add(dayWord); row.Children.Add(diff); row.Children.Add(time);
            updates.Add(() =>
            {
                var wall = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone) + TimeSpan.FromMinutes(_worldShift);
                bool day = wall.Hour is >= 6 and < 19;
                var reading = WorldReading(name, here);
                if (reading is { } r)
                {
                    // The picture of the weather there; its temperature is the one now (the slider moves the clock, not the weather).
                    setPicture(r.Code, _worldShift == 0 ? r.Daylight : day);
                    picture.Visibility = Visibility.Visible; glyph.Visibility = Visibility.Collapsed;
                    degrees.Text = DockReplacementWeather.Temp(r.Temperature, (Application.Current as App)?.Settings.Weather.Temperature ?? TemperatureUnit.Celsius);
                }
                else
                {
                    picture.Visibility = Visibility.Collapsed; glyph.Visibility = Visibility.Visible; degrees.Text = "";
                    glyph.Text = day ? "\uE706" : "\uE708"; glyph.Foreground = UI.Brush(day ? "#FFB020" : "#7C6CF2");
                }
                time.Text = wall.ToString("t", CultureInfo.CurrentCulture);
                time.Foreground = UI.Brush(_worldShift != 0 ? "#4C9AFF" : look.Primary);
                var here0 = DateTime.Now.Date;
                dayWord.Text = wall.Date > here0 ? Loc.T("明天", "tomorrow") : wall.Date < here0 ? Loc.T("昨天", "yesterday") : "";
            });
            // Up, down and delete over the day and the difference while the pointer is on a city (not on Here).
            StackPanel? tools = null;
            if (!here)
            {
                void Shift(int by) => WorldSettings(c =>
                {
                    int i = c.IndexOf(name), j = i + by;
                    if (i < 0 || j < 0 || j >= c.Count) return;
                    (c[i], c[j]) = (c[j], c[i]);
                    _worldChosen = at + by;
                });
                tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
                tools.Children.Add(GithubKey("\uE70E", Loc.T("上移", "Move up"), look, () => Shift(-1)));
                tools.Children.Add(GithubKey("\uE70D", Loc.T("下移", "Move down"), look, () => Shift(1)));
                tools.Children.Add(GithubKey("\uE711", Loc.T("移除", "Remove"), look, () => WorldSettings(c => { c.Remove(name); _worldChosen = 0; })));
                Grid.SetColumn(tools, 5); row.Children.Add(tools);
            }
            var card = new Border { Child = row, CornerRadius = new CornerRadius(10), Background = at == _worldChosen ? UI.Brush("#1FFFFFFF") : Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
            // The buttons show while the pointer is anywhere on the row: the card is what is hit, the row has gaps.
            if (tools is not null) { card.MouseEnter += (_, _) => tools.Visibility = Visibility.Visible; card.MouseLeave += (_, _) => tools.Visibility = Visibility.Collapsed; }
            card.MouseLeftButtonUp += (_, _) => { _worldChosen = at; WorldRefresh(); };
            card.MouseRightButtonUp += (_, e) =>
            {
                if (here) return;
                var menu = new ContextMenu();
                var remove = new MenuItem { Header = Loc.T("移除", "Remove") };
                remove.Click += (_, _) => WorldSettings(c => { c.Remove(name); _worldChosen = 0; });
                menu.Items.Add(remove); menu.IsOpen = true; e.Handled = true;
            };
            list.Children.Add(card);
        }
        grid.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false });
        var slider = WorldSlider(look, out var noteUpdate);
        Grid.SetRow(slider, 1); grid.Children.Add(slider);
        _worldUpdate = () => { foreach (var u in updates) u(); noteUpdate(); };
        _worldUpdate();
        return grid;
    }

    private static string WorldDiff(TimeZoneInfo zone)
    {
        var d = zone.GetUtcOffset(DateTime.UtcNow) - TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow);
        if (d == TimeSpan.Zero) return "0 h";
        string sign = d < TimeSpan.Zero ? "-" : "+";
        d = d.Duration();
        return $"{sign}{(d.Minutes == 0 ? $"{(int)d.TotalHours} h" : $"{(int)d.TotalHours} h {d.Minutes} min")}";
    }

    // The slider under the list: the middle is now; a step is half an hour, twelve hours each way. Moving it changes only the times (_worldUpdate).
    private FrameworkElement WorldSlider(PanelLook look, out Action noteUpdate)
    {
        var row = new Grid { Margin = new Thickness(2, 0, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        var track = new Grid { Height = 20, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        var rail = new Border { Height = 3, CornerRadius = new CornerRadius(2), Background = UI.Brush("#26FFFFFF"), VerticalAlignment = VerticalAlignment.Center };
        var fill = new Border { Height = 3, CornerRadius = new CornerRadius(2), Background = UI.Brush(look.Secondary), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var thumb = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(rail); track.Children.Add(fill); track.Children.Add(thumb);
        void Place()
        {
            double room = Math.Max(0, track.ActualWidth - 14), f = (_worldShift + WorldReach) / (2d * WorldReach);
            thumb.Margin = new Thickness(room * f, 0, 0, 0);
            fill.Width = 7 + room * f;
        }
        track.SizeChanged += (_, _) => Place();
        track.Loaded += (_, _) => Place();

        var note = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var noteText = UI.Centered("", 12, look.Secondary);
        var reset = GithubKey("\uE777", Loc.T("回到现在", "Back to now"), look, () => { _worldShift = 0; Place(); _worldUpdate?.Invoke(); });
        note.Children.Add(noteText); note.Children.Add(reset);
        noteUpdate = () =>
        {
            noteText.Text = _worldShift == 0 ? Loc.T("现在", "Now") : $"{(_worldShift < 0 ? "-" : "+")}{Math.Abs(_worldShift) / 60} h{(Math.Abs(_worldShift) % 60 != 0 ? $" {Math.Abs(_worldShift) % 60} min" : "")}";
            reset.Visibility = _worldShift == 0 ? Visibility.Collapsed : Visibility.Visible;
            Place();
        };

        void Move(System.Windows.Input.MouseEventArgs e)
        {
            double f = Math.Clamp((e.GetPosition(track).X - 7) / Math.Max(1, track.ActualWidth - 14), 0, 1);
            int value = (int)(Math.Round((f * 2 * WorldReach - WorldReach) / WorldStep) * WorldStep);
            if (Math.Abs(value) < WorldStep) value = 0;
            if (value == _worldShift) return;
            _worldShift = value; _worldUpdate?.Invoke();
        }
        bool down = false;
        track.MouseLeftButtonDown += (_, e) => { down = true; track.CaptureMouse(); Move(e); e.Handled = true; };
        track.MouseMove += (_, e) => { if (down) Move(e); };
        track.MouseLeftButtonUp += (_, _) => { down = false; track.ReleaseMouseCapture(); };
        row.Children.Add(track);
        Grid.SetColumn(note, 1); row.Children.Add(note);
        return row;
    }

    private FrameworkElement WorldSearch(PanelLook look)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
        grid.RowDefinitions.Add(new RowDefinition());
        var field = new Grid();
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        field.ColumnDefinitions.Add(new ColumnDefinition());
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glass = new TextBlock { Text = "\uE721", FontFamily = Symbols, FontSize = 13, Foreground = UI.Brush(look.Tertiary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var hint = UI.Centered(Loc.T("搜索城市或时区，例如 Tokyo", "Search for a city or time zone, e.g. Tokyo"), 14, look.Tertiary); hint.HorizontalAlignment = HorizontalAlignment.Left; hint.IsHitTestVisible = false; hint.Margin = new Thickness(4, 0, 0, 0);
        var box = new TextBox { Text = _worldQuery, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = UI.Brush(look.Primary), CaretBrush = UI.Brush(look.Primary), FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center };
        var cancel = UI.Centered(Loc.T("取消", "Cancel"), 12, look.Tertiary); cancel.Margin = new Thickness(8, 0, 12, 0); cancel.Cursor = System.Windows.Input.Cursors.Hand;
        cancel.MouseLeftButtonUp += (_, _) => { _worldAdding = false; WorldRefresh(); };
        Grid.SetColumn(box, 1); Grid.SetColumn(hint, 1); Grid.SetColumn(cancel, 2);
        field.Children.Add(glass); field.Children.Add(box); field.Children.Add(hint); field.Children.Add(cancel);
        grid.Children.Add(new Border { Child = field, CornerRadius = new CornerRadius(10), Background = UI.Brush("#14FFFFFF") });

        var results = new StackPanel();
        void Fill()
        {
            results.Children.Clear();
            string q = box.Text.Trim();
            var taken = DockWorldList;
            foreach (var (city, zoneId) in WorldClocks.Cities.Where(c => q.Length > 0 && (c.City.Contains(q, StringComparison.CurrentCultureIgnoreCase) || c.Zone.Contains(q.Replace(' ', '_'), StringComparison.OrdinalIgnoreCase))).Take(60))
            {
                var zone = WorldClocks.Zone(city);
                bool have = taken.Contains(city);
                var row = new Grid { Height = 32, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, Opacity = have ? 0.4 : 1 };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                name.Children.Add(UI.Centered(city, 13.5, look.Primary));
                if (zone is not null) name.Children.Add(UI.Centered(Region(zone), 11.5, look.Tertiary).Also(t => t.Margin = new Thickness(8, 0, 0, 0)));
                var off = UI.Centered(zone is null ? "" : Offset(zone), 12, look.Tertiary); off.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(off, 1);
                row.Children.Add(name); row.Children.Add(off);
                if (!have) row.MouseLeftButtonUp += (_, _) => { WorldSettings(c => c.Add(city)); _worldAdding = false; _worldChosen = DockWorldList.Count; };
                results.Children.Add(row);
            }
        }
        box.TextChanged += (_, _) => { _worldQuery = box.Text; hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Fill(); };
        box.Loaded += (_, _) => { box.Focus(); box.CaretIndex = box.Text.Length; };
        Fill();
        var scroll = new ScrollViewer { Content = results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        Grid.SetRow(scroll, 2); grid.Children.Add(scroll);
        return grid;
    }

    // The chosen place: its name, the sun where the weather is read (Here), the golden hours, and the moon.
    private FrameworkElement WorldCard_((string Name, string Sub, TimeZoneInfo Zone, bool Here) place, PanelLook look)
    {
        var stack = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new TextBlock { Text = "\uE81D", FontFamily = Symbols, FontSize = 11, Foreground = UI.Brush(look.Tertiary), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        head.Children.Add(UI.Centered(place.Here ? (Host.CurrentWeather?.Place?.Name ?? place.Name) : place.Name, 14, look.Primary, FontWeights.SemiBold));
        stack.Children.Add(head);
        string Time(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, place.Zone).ToString("t", CultureInfo.CurrentCulture);
        var point = WorldReading(place.Name, place.Here)?.Place;
        FrameworkElement Pair(string label, string value)
        {
            var p = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            p.Children.Add(UI.Centered(label, 11.5, look.Tertiary).Also(t => t.HorizontalAlignment = HorizontalAlignment.Left));
            p.Children.Add(UI.Centered(value, 13, look.Primary, FontWeights.SemiBold).Also(t => t.HorizontalAlignment = HorizontalAlignment.Left));
            return p;
        }
        if (point is { } at && SunMoon.Sun(DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, place.Zone)), at.Latitude, at.Longitude) is { } sun)
        {
            var two = new Grid { Margin = new Thickness(0) };
            two.ColumnDefinitions.Add(new ColumnDefinition()); two.ColumnDefinitions.Add(new ColumnDefinition());
            var rise = Pair(Loc.T("日出", "Sunrise"), Time(sun.Rise)); var set = Pair(Loc.T("日落", "Sunset"), Time(sun.Set));
            Grid.SetColumn(set, 1); two.Children.Add(rise); two.Children.Add(set);
            stack.Children.Add(two);
            string Range(DateTime a, DateTime b) => $"{Time(a)} to {Time(b)}";
            stack.Children.Add(Pair(Loc.T("黄金时刻", "Golden hour"), Range(sun.Rise.AddMinutes(-26), sun.Rise.AddMinutes(64)) + "\n" + Range(sun.Set.AddMinutes(-64), sun.Set.AddMinutes(26))));
        }
        else stack.Children.Add(Pair(Loc.T("时差", "Time zone"), place.Here ? Offset(place.Zone) : $"{Offset(place.Zone)} · {WorldDiff(place.Zone)}"));
        var phase = SunMoon.Phase(DateTime.UtcNow);
        var moon = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var disc = MainWindow.Moon(phase, 34, Brushes.White, UI.Brush("#33FFFFFF"));
        disc.Margin = new Thickness(0, 0, 10, 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(UI.Centered(phase.Name, 13, look.Primary, FontWeights.SemiBold).Also(t => t.HorizontalAlignment = HorizontalAlignment.Left));
        words.Children.Add(UI.Centered($"{Math.Round(phase.Lit * 100)} % lit", 11.5, look.Tertiary).Also(t => t.HorizontalAlignment = HorizontalAlignment.Left));
        moon.Children.Add(disc); moon.Children.Add(words);
        stack.Children.Add(moon);
        return new Border { Child = stack, CornerRadius = new CornerRadius(12), Background = UI.Brush("#14FFFFFF"), Padding = new Thickness(14, 12, 14, 12) };
    }
}
