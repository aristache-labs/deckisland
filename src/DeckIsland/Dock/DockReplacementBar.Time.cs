using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Modules;
using T = DeckIsland.Core.DockReplacementTime;

namespace DeckIsland;

// The time widgets (Step 27), after Crest's TimeFaces, TimerRing and ProductivityFaces: the clock's other versions (Analog, Two time
// zones, Flip, Segment, Time and weather), Time progress (day, month, year), Date (full, sheet, week), World time (one city, cities),
// Timer (countdown, ring) and Stopwatch. Each face is as wide as the widest it can write, so nothing moves at midnight, and ticks with
// the minute while the bar shows it. The zones are Settings → Clock's world clocks; the timer and the stopwatch are the Timers
// module's, drawn by its own compact view while one runs.
internal sealed partial class DockReplacementBar
{
    private readonly Dictionary<string, FrameworkElement> _hostOf = [];
    private static readonly Brush CalendarRed = Frozen(Color.FromRgb(0xFF, 0x45, 0x3A));
    private static bool IsTime(string id) => id is "progress" or "date" or "world" or "timer" or "stopwatch";
    // Settings → Basics → Widgets & tabs → Clock's time format.
    private static CultureInfo ClockCulture => DockReplacementClock.Culture(CultureInfo.CurrentCulture, (Application.Current as App)?.Settings.TimeFormat ?? ClockTimeFormat.System);
    private static bool H12 => ClockCulture.DateTimeFormat.ShortTimePattern.Contains('h');
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpper(s[0], CultureInfo.CurrentCulture) + s[1..];
    // The Two time zones clock's second city.
    internal static string SecondCity(DockReplacementSettings s) =>
        T.SecondCity(s.ClockCity, (Application.Current as App)?.Settings is { } app ? app.DockWorldCities ?? app.WorldClocks : []);
    private IReadOnlyList<(string City, TimeZoneInfo Zone)> Cities => Invented ? SampleCities :
        [.. DockWorldList.Select(c => (City: c, Zone: WorldClocks.Zone(c))).Where(c => c.Zone is not null).Select(c => (c.City, c.Zone!))];

    // A widget redrawn at each minute (each second for the timer and the stopwatch), and on a weather or module change.
    private FrameworkElement TimeItem(string id, Func<(FrameworkElement? Body, string? Words)> face, bool seconds = false, Action<bool>? present = null)
    {
        var host = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        var border = new Border { Padding = new Thickness(8, 0, 8, 0), Height = Height, Child = host, Background = Brushes.Transparent };
        var button = BarButton(DockItemInfo.Name(id), border);
        void Draw()
        {
            var (body, words) = face();
            host.Content = body ?? new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = Symbols, FontSize = _icon * 0.75, Foreground = _ink, Opacity = DockReplacementWindowsButtons.Dim };
            AutomationProperties.SetName(button, words is null ? DockItemInfo.Name(id) : $"{DockItemInfo.Name(id)}: {words}");
            // Keep awake is its icon alone; the time left is in its tooltip.
            if (id == "keepawake") button.ToolTip = words is null ? null : $"{DockItemInfo.Name(id)}: {words}";
        }
        var tick = new DispatcherTimer(DispatcherPriority.Background);
        tick.Tick += (_, _) => { Draw(); tick.Interval = DockReplacementClock.NextTick(DateTime.Now, seconds); };
        void Changed() => Dispatcher.BeginInvoke(Draw, DispatcherPriority.Background);
        button.Loaded += (_, _) => { _redraws.Add(Draw); Host.WeatherChanged += Changed; present?.Invoke(true); tick.Interval = DockReplacementClock.NextTick(DateTime.Now, seconds); tick.Start(); Draw(); };
        button.Unloaded += (_, _) => { _redraws.Remove(Draw); Host.WeatherChanged -= Changed; present?.Invoke(false); tick.Stop(); };
        Draw();
        _hostOf[id] = host;
        if (id == "clock") _clockButton = button;
        if (id == "weather") _weatherButton = button;
        return _tiles ? Surface(button, TileRadius()) : button;
    }

    private FrameworkElement TimeWidget(string id) => id switch
    {
        "progress" => TimeItem(id, ProgressFace),
        "date" => Variant("date") == "week"
            ? TimeItem(id, () => (WeekFace(), DateTime.Now.ToString("D", CultureInfo.CurrentCulture)), present: WeatherWanted())
            : TimeItem(id, () => (Variant("date") == "sheet" ? SheetFace() : FullDateFace(), DateTime.Now.ToString("D", CultureInfo.CurrentCulture))),
        "world" => TimeItem(id, WorldFace),
        _ => ModuleTimerItem(id),
    };

    // The clock in a version past the digital one; null keeps ClockItem's own.
    private FrameworkElement? ClockVersion()
    {
        string v = Variant("clock");
        string Words() => DateTime.Now.ToString("t", ClockCulture);
        return v switch
        {
            "analog" => TimeItem("clock", () => (Dial(DateTime.Now, T.Analog * K), Words())),
            "zones" => TimeItem("clock", ZonesFace),
            "flip" => TimeItem("clock", () => (FlipFace(), Words())),
            "segment" => TimeItem("clock", () => (SegmentFace(), Words())),
            "weather" => TimeItem("clock", () => (ClockWeatherFace(), Words()), present: WeatherWanted()),
            "cardclock" => TimeItem("clock", () => (CardClockFace(), Words()), seconds: _settings.ClockSeconds),
            "cardtoday" => TimeItem("clock", () => (CardTodayFace(), Words()), seconds: _settings.ClockSeconds, present: WeatherWanted()),
            "cardflip" => TimeItem("clock", () => (CardFlipFace(), Words())),
            _ => null,
        };
    }

    // The Time and weather clock's weather half: a click on it opens the weather, the rest of the clock opens the calendar. The item takes
    // the press itself (Place), so the click is placed by where the pointer is.
    private FrameworkElement? _weatherSlot;
    public void ClockClick()
    {
        bool weather = Variant("clock") == "weather" && _weatherSlot is { IsLoaded: true } slot
            && System.Windows.Input.Mouse.GetPosition(slot) is var at && at.X >= 0 && at.Y >= 0 && at.X < slot.ActualWidth && at.Y < slot.ActualHeight;
        if (weather) ToggleWeather(); else ToggleClock();
    }

    private Action<bool> WeatherWanted() { var key = new object(); return on => Host.PresentWeather(key, on); }

    private TextBlock Line(string text, double size, double opacity = 1, FontWeight? weight = null)
    {
        var t = Small(text, size, _ink, weight ?? FontWeights.Medium);
        t.Opacity = opacity;
        return t;
    }

    // ---- Clock versions ----

    // A dial: four marks, the hour and minute hands, a centre dot; `zone` for another city's wall time.
    private FrameworkElement Dial(DateTime wall, double size)
    {
        var (hour, minute) = T.HandAngles(wall.Hour, wall.Minute);
        var canvas = new Canvas { Width = 40, Height = 40, LayoutTransform = new ScaleTransform(size / 40, size / 40), VerticalAlignment = VerticalAlignment.Center };
        canvas.Children.Add(Placed(new Ellipse { Width = 38, Height = 38, Fill = MediaFill(0.14) }, 1, 1));
        foreach (int a in new[] { 0, 90, 180, 270 })
            canvas.Children.Add(new System.Windows.Shapes.Line { X1 = 20, Y1 = 5.5, X2 = 20, Y2 = 3, Stroke = _ink, Opacity = 0.45, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = new RotateTransform(a, 20, 20) });
        foreach (var (angle, length, thickness) in new[] { (hour, 9.5, 3.4), (minute, 14.0, 2.2) })
            canvas.Children.Add(new System.Windows.Shapes.Line { X1 = 20, Y1 = 20, X2 = 20, Y2 = 20 - length, Stroke = _ink, StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = new RotateTransform(angle, 20, 20) });
        canvas.Children.Add(Placed(new Ellipse { Width = 4.8, Height = 4.8, Fill = _ink }, 17.6, 17.6));
        return canvas;
    }

    private static DateTime WallTime(TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);
    private static string Diff(TimeZoneInfo zone) => T.FormatDiff(T.ZoneDiff(DateTime.UtcNow, zone, TimeZoneInfo.Local));
    private static string Short(DateTime t) => t.ToString("t", ClockCulture);

    // Two time zones: the time here over the second city, its UTC offset (as its search in Settings shows it) and its time.
    private (FrameworkElement?, string?) ZonesFace()
    {
        string city = Showcase.On ? SampleCities[0].City : SecondCity(_settings);
        var zone = WorldClocks.Zone(city) ?? TimeZoneInfo.Local;
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(Line(Short(DateTime.Now), 13));
        var second = Row(4 * K);
        second.Children.Add(Line(city, 11, 0.7));
        second.Children.Add(Line(Offset(zone), 11, 0.45));
        second.Children.Add(Line(Short(WallTime(zone)), 11));
        column.Children.Add(second);
        return (column, $"{Short(DateTime.Now)}, {city} {Short(WallTime(zone))}");
    }

    private string Period(DateTime t) => H12 ? t.ToString("tt", ClockCulture) : "";

    private string? _flipWas;

    // Flip cards: four 12 x 22 cards around a colon, a seam across each, then the day period on a 12-hour clock.
    private FrameworkElement FlipFace()
    {
        var now = DateTime.Now;
        var row = Row(4 * K);
        var cards = Row(2 * K);
        string text = T.ClockText(now.Hour, now.Minute, H12), was = _flipWas ?? text;
        _flipWas = text;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == ':') { var colon = Line(":", 15, 0.6, FontWeights.SemiBold); colon.Width = 6 * K; cards.Children.Add(colon); continue; }
            var card = new Grid { Width = 12 * K, Height = 22 * K };
            if (i >= was.Length || was[i] != c) Turn(card);
            card.Children.Add(new Border { CornerRadius = new CornerRadius(5 * K), Background = MediaFill(0.14) });
            card.Children.Add(Line(c.ToString(), 15, 1, FontWeights.SemiBold));
            card.Children.Add(new Border { Height = 1, Background = Frozen(_tint), Opacity = 0.45, VerticalAlignment = VerticalAlignment.Center });
            cards.Children.Add(card);
        }
        row.Children.Add(cards);
        if (H12) row.Children.Add(Line(Period(now), 11, 0.6));
        return row;
    }

    // Seven segments, 18 tall, with their unlit ghosts; nothing blinks.
    private FrameworkElement SegmentFace()
    {
        var now = DateTime.Now;
        var row = Row(4 * K);
        var digits = Row(3 * K);
        foreach (char c in T.ClockText(now.Hour, now.Minute, H12))
            digits.Children.Add(c == ':' ? SegmentColon() : SegmentDigit(c - '0'));
        row.Children.Add(digits);
        if (H12) row.Children.Add(Line(Period(now), 11, 0.6));
        return row;
    }

    // Which of a, b, c, d, e, f, g each figure lights.
    private static readonly string[] Lit = ["abcdef", "bc", "abdeg", "abcdg", "bcfg", "acdfg", "acdefg", "abc", "abcdefg", "abcdfg"];

    private FrameworkElement SegmentDigit(int digit)
    {
        double w = 9, h = 18, t = 2;
        var canvas = new Canvas { Width = w, Height = h, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center };
        (char Name, double X, double Y, double W, double H)[] parts =
        [
            ('a', t, 0, w - 2 * t, t), ('g', t, (h - t) / 2, w - 2 * t, t), ('d', t, h - t, w - 2 * t, t),
            ('f', 0, t, t, (h - 3 * t) / 2), ('b', w - t, t, t, (h - 3 * t) / 2),
            ('e', 0, (h + t) / 2, t, (h - 3 * t) / 2), ('c', w - t, (h + t) / 2, t, (h - 3 * t) / 2),
        ];
        foreach (var (name, x, y, pw, ph) in parts)
            canvas.Children.Add(Placed(new Rectangle { Width = pw, Height = ph, RadiusX = 1, RadiusY = 1, Fill = _ink, Opacity = Lit[digit].Contains(name) ? 1 : 0.12 }, x, y));
        return canvas;
    }

    private FrameworkElement SegmentColon()
    {
        var canvas = new Canvas { Width = 2, Height = 18, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center };
        canvas.Children.Add(Placed(new Rectangle { Width = 2, Height = 2, Fill = _ink }, 0, 5));
        canvas.Children.Add(Placed(new Rectangle { Width = 2, Height = 2, Fill = _ink }, 0, 11));
        return canvas;
    }

    // The clock sizes the weather to its current reading; the week keeps a fixed slot.
    private FrameworkElement WeatherSlot(bool clock = false)
    {
        var row = Row(4 * K);
        row.Background = Brushes.Transparent;
        if (clock) _weatherSlot = row;
        else row.Width = 56 * K;
        if (WeatherReadingNow is not { } r) { row.Children.Add(MediaGlyph("", (clock ? 22 : 15) * K, 0.35)); return row; }
        var (icon, setIcon) = DockShared.StaticWeatherPicture((clock ? 28 : 18) * K);
        setIcon(r.Code, r.Daylight);
        row.Children.Add(icon);
        row.Children.Add(Line(DockReplacementWeather.Temp(r.Temperature, (Application.Current as App)?.Settings.Weather.Temperature ?? TemperatureUnit.Celsius), clock ? 15 : 13, 1, FontWeights.SemiBold));
        return row;
    }

    private FrameworkElement ClockWeatherFace()
    {
        var now = DateTime.Now;
        var row = Row(8 * K);
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(Line(DockReplacementClock.TimeText(now, false, ClockCulture), 13));
        column.Children.Add(Line(DockReplacementClock.DateText(now, CultureInfo.CurrentCulture), 11));
        row.Children.Add(column);
        row.Children.Add(WeatherSlot(clock: true));
        return row;
    }

    // ---- Time progress ----

    private (FrameworkElement?, string?) ProgressFace()
    {
        string span = Variant("progress") is { Length: > 0 } s ? s : "day";
        var now = DateTime.Now;
        double share = T.ShareOf(now, span);
        int percent = T.PercentOf(share);
        string name = Cap(span switch { "month" => now.ToString("MMMM", CultureInfo.CurrentCulture), "year" => now.Year.ToString(CultureInfo.CurrentCulture), _ => now.ToString("dddd", CultureInfo.CurrentCulture) });
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 96 * K };
        var top = new DockPanel { LastChildFill = false };
        var label = Line(name, 11, 0.6); DockPanel.SetDock(label, Dock.Left);
        var figure = Line($"{percent}%", 11); DockPanel.SetDock(figure, Dock.Right);
        top.Children.Add(label); top.Children.Add(figure);
        column.Children.Add(top);
        var bar = Meter(share, 96 * K, 4 * K, _ink);
        bar.Margin = new Thickness(0, 4 * K, 0, 0);
        column.Children.Add(bar);
        return (column, $"{name} {percent}%");
    }

    // ---- Date ----

    private FrameworkElement FullDateFace()
    {
        var now = DateTime.Now;
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(Line(Cap(now.ToString("dddd", CultureInfo.CurrentCulture)), 13));
        column.Children.Add(Line(now.ToString("D", CultureInfo.CurrentCulture).Replace(now.ToString("dddd", CultureInfo.CurrentCulture), "").Trim(' ', ','), 11));
        return column;
    }

    // A calendar sheet: the month in capitals, in the calendar's red, over the day.
    private FrameworkElement SheetFace()
    {
        var now = DateTime.Now;
        var sheet = new Border { CornerRadius = new CornerRadius(6 * K), Background = MediaFill(0.14), Height = 28 * K, MinWidth = 30 * K, Padding = new Thickness(4 * K, 0, 4 * K, 0) };
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var month = Small(now.ToString("MMM", CultureInfo.CurrentCulture).ToUpper(CultureInfo.CurrentCulture).TrimEnd('.'), 9, _highContrast ? _ink : CalendarRed, FontWeights.SemiBold);
        column.Children.Add(month);
        column.Children.Add(Line(now.Day.ToString(CultureInfo.InvariantCulture), 14, 1, FontWeights.SemiBold));
        sheet.Child = column;
        return sheet;
    }

    // This week from the language's first day, today on a tile, then the weather now.
    private FrameworkElement WeekFace()
    {
        var now = DateTime.Now;
        var row = Row(6 * K);
        var days = Row(0);
        foreach (var day in T.WeekOf(now, CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek))
        {
            bool today = day == now.Date;
            var cell = new Border { Width = 20 * K, Height = 28 * K, CornerRadius = new CornerRadius(6 * K), Background = today ? MediaFill(0.14) : Brushes.Transparent };
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            column.Children.Add(Line(CultureInfo.CurrentCulture.DateTimeFormat.GetShortestDayName(day.DayOfWeek)[..1].ToUpper(CultureInfo.CurrentCulture), 9.5, today ? 1 : 0.6));
            column.Children.Add(Line(day.Day.ToString(CultureInfo.InvariantCulture), 9.5, today ? 1 : 0.6));
            cell.Child = column;
            days.Children.Add(cell);
        }
        row.Children.Add(days);
        row.Children.Add(WeatherSlot());
        return row;
    }

    // ---- World time ----

    private (FrameworkElement?, string?) WorldFace()
    {
        var cities = Cities;
        if (cities.Count == 0) return (null, Loc.T("在设置 → 时钟中添加城市", "Add a city in Settings → Clock"));
        if (Variant("world") == "cities")
        {
            var row = Row(10 * K);
            foreach (var (city, zone) in cities.Take(T.MaxCities))
            {
                var wall = WallTime(zone);
                var one = Row(4 * K);
                one.Children.Add(Dial(wall, T.CityDial * K));
                var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 56 * K };
                var name = Line(city, 10.5, 0.6); name.TextTrimming = TextTrimming.CharacterEllipsis;
                column.Children.Add(name);
                column.Children.Add(Line(Short(wall), 10.5));
                one.Children.Add(column);
                row.Children.Add(one);
            }
            return (row, string.Join(", ", cities.Take(T.MaxCities).Select(c => $"{c.City} {Short(WallTime(c.Zone))}")));
        }
        var (first, firstZone) = cities[0];
        var world = Row(6 * K);
        world.Children.Add(Line(Short(WallTime(firstZone)), 15, 1, FontWeights.SemiBold));
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 72 * K };
        var cityLine = Line(first, 10.5, 0.6); cityLine.TextTrimming = TextTrimming.CharacterEllipsis;
        lines.Children.Add(cityLine);
        lines.Children.Add(Line(Diff(firstZone), 10.5, 0.45));
        world.Children.Add(lines);
        return (world, $"{first} {Short(WallTime(firstZone))}, {Diff(firstZone)}");
    }

    // ---- Timer and stopwatch: the same Timers module session as the island (Crest's bar faces) ----

    private Contribution<IModuleActivity>? TimerEntry() =>
        Host.Modules?.Registry.List<IModuleActivity>().FirstOrDefault(e => e.ModuleId == "timers");

    private ActivityState? TimerState() =>
        TimerEntry() is { } e ? Host.Modules!.Invoke(e.ModuleId, "activity state", () => e.Value.State) : null;

    private FrameworkElement ModuleTimerItem(string id)
    {
        bool stopwatch = id == "stopwatch";
        bool Mine(ActivityState? s) => s is { Active: true } && s.Indeterminate == stopwatch;
        FrameworkElement? Face()
        {
            var s = TimerState();
            if (!Mine(s)) return null;
            var accent = TryBrush(s!.Accent.Length > 0 ? s.Accent : "#FF9F0A") ?? TimerTint;
            if (!stopwatch && Variant("timer") == "ring")
            {
                double d = T.TimerRing * K;
                var ring = new Grid { Width = d, Height = d };
                ring.Children.Add(new Ellipse { Stroke = _ink, StrokeThickness = 2 * K, Opacity = 0.25 });
                double left = Math.Clamp(1 - s.Progress, 0, 1);
                if (left > 0) ring.Children.Add(new Grid { Children = { Arc(d, 2 * K, left, accent) }, RenderTransform = new ScaleTransform(-1, 1, d / 2, d / 2) });
                return ring;
            }
            // Crest: icon + time in the timer colour (dimmed while paused); stopwatch adds a flag and lap count.
            string text = T.Elapsed(TimeSpan.FromSeconds(Math.Max(0, s.Seconds)));
            Brush ink = accent;
            if (s.Passive)
            {
                var c = accent is SolidColorBrush sb ? sb.Color : Color.FromRgb(0xFF, 0x9F, 0x0A);
                ink = new SolidColorBrush(c) { Opacity = 0.55 };
                ink.Freeze();
            }
            var row = Row(4 * K);
            row.Children.Add(MediaGlyph("\uE916", 15 * K).Also(g => g.Foreground = ink));
            row.Children.Add(Small(text, 12.5 * K, ink, FontWeights.SemiBold));
            if (stopwatch && s.Laps > 0)
            {
                var laps = Row(2 * K);
                laps.Margin = new Thickness(2 * K, 0, 0, 0);
                laps.Opacity = 0.5;
                laps.Children.Add(MediaGlyph("\uE7C1", 10 * K));
                laps.Children.Add(Small(s.Laps.ToString(CultureInfo.CurrentCulture), 10.5 * K, _ink, FontWeights.Medium));
                row.Children.Add(laps);
            }
            return row;
        }
        string? Words()
        {
            var s = TimerState();
            if (!Mine(s)) return null;
            string text = T.Elapsed(TimeSpan.FromSeconds(Math.Max(0, s!.Seconds)));
            return stopwatch && s.Laps > 0 ? $"{text}, {Loc.T($"{s.Laps} 段", $"{s.Laps} laps")}" : text;
        }
        return TimeItem(id, () => (Face(), Words()), seconds: true, present: on =>
        {
            if (TimerEntry() is not { } entry) return;
            if (on) entry.Value.Changed += Redraw; else entry.Value.Changed -= Redraw;
        });
    }

    private static Brush? TryBrush(string hex)
    {
        try { return (Brush)new BrushConverter().ConvertFromString(hex)!; }
        catch (FormatException) { return null; }
    }

    /// <summary>Stopwatch click: start or pause the island Timers stopwatch; if another mode is running, open Timers instead.</summary>
    public void StopwatchClick()
    {
        if (TimerState() is { Active: true, Indeterminate: false }) { OpenTimers("arm-stopwatch"); return; }
        _ = Host.InvokeModuleCommandAsync("timers:stopwatch");
    }

    /// <summary>Timer click: open the island Timers page on countdown (Crest opens its Timer tool).</summary>
    public void TimerClick() => OpenTimers("arm-countdown");

    /// <summary>Stopwatch menu: Lap, Reset, Show laps — same session as the island (Crest's WidgetMenu).</summary>
    public (string Header, Action? Click)[] StopwatchRows()
    {
        var s = TimerState();
        bool mine = s is { Active: true, Indeterminate: true };
        bool canLap = Host.ModuleCommands().Any(entry => entry.Id == "timers:lap" && entry.Value.CanExecute);
        return
        [
            (Loc.T("计次", "Lap"), canLap ? () => _ = Host.InvokeModuleCommandAsync("timers:lap") : null),
            (Loc.T("重置", "Reset"), mine ? () =>
            {
                if (TimerState() is { Active: true, Indeterminate: true })
                    _ = Host.InvokeModuleCommandAsync("timers:stop");
            } : null),
            (Loc.T("显示分段", "Show laps"), () => OpenTimers("arm-stopwatch")),
        ];
    }

    private void OpenTimers(string arm)
    {
        _ = Host.InvokeModuleCommandAsync("timers:" + arm);
        Host.Deck?.OpenModulePageFromSettings("timers:timers");
    }
}
