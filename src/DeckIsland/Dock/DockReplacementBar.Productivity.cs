using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;
using DeckIsland.Native;
using P = DeckIsland.Core.DockReplacementProductivity;

namespace DeckIsland;

// The weather's versions and the productivity widgets (Step 28), after Crest's WeatherFaces, NextEventPart and ProductivityFaces:
// Weather (icon, condition, the next three hours, details, the next days, sunrise and sunset), Next event, Next to-do, Note preview and
// Keep awake. The forecast, the calendar and the planner are DeckIsland's own (App.CurrentWeather, App.CalendarEvents, App.Agenda);
// Keep awake is Quick Settings' (QuickSystem), timed here as Crest's is.
internal sealed partial class DockReplacementBar
{
    private static bool IsProductivity(string id) => id is "calendar" or "todo" or "note" or "keepawake";
    private static DateTime? _awakeUntil;
    private static DispatcherTimer? _awakeTimer;
    private static EventHandler? _awakeEnd;
    // The duration picked (minutes), null for until turned off; the menu checks it.
    private static int? _awakeMinutes;
    private Brush Hex(string hex) { try { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; } catch (FormatException) { return _ink; } }

    private FrameworkElement ProductivityWidget(string id) => id switch
    {
        "calendar" => TimeItem(id, NextEventFace, present: on =>
        {
            if (on) { _hardwareShown.Add(id); Host.CalendarUpdated += Redraw; Host.Agenda.Changed += Redraw; Host.RefreshCalendarIfOld(TimeSpan.FromMinutes(5)); }
            else { _hardwareShown.Remove(id); Host.CalendarUpdated -= Redraw; Host.Agenda.Changed -= Redraw; }
            Host.PresentBarWidgets(this, _hardwareShown.Count > 0 ? _hardwareShown : null);
        }),
        "todo" => TimeItem(id, TodoFace, present: on => { if (on) Host.Agenda.Changed += Redraw; else Host.Agenda.Changed -= Redraw; }),
        "note" => TimeItem(id, NoteFace, present: on => { if (on) Host.Agenda.Changed += Redraw; else Host.Agenda.Changed -= Redraw; }),
        _ => TimeItem(id, AwakeFace),
    };

    // A planner or calendar change draws the bar's faces again at its next tick; the bar is rebuilt rarely, so a full redraw is cheap.
    private void Redraw() => Dispatcher.BeginInvoke(() => { foreach (var r in _redraws) r(); }, DispatcherPriority.Background);
    private readonly List<Action> _redraws = [];

    // ---- Weather versions ----

    private FrameworkElement? WeatherVersion()
    {
        string v = Variant("weather");
        if (v is "" or "temp") return null;
        var item = TimeItem("weather", () => WeatherFace(v), present: WeatherWanted());
        return item;
    }

    private (FrameworkElement Icon, Action<int?, bool> Set) Picture(double size) => DockShared.StaticWeatherPicture(size * K);
    private string Deg(double? t) => t is { } x ? DockReplacementWeather.Temp(x, (Application.Current as App)?.Settings.Weather.Temperature ?? TemperatureUnit.Celsius) : "–";

    private (FrameworkElement?, string?) WeatherFace(string v)
    {
        if (WeatherReadingNow is not { } r) return (null, null);
        string condition = MainWindow.WeatherCondition(r.Code, r.Daylight).Condition, words = $"{Deg(r.Temperature)}, {condition}";
        var today = r.Days.FirstOrDefault(d => d.Date == DateOnly.FromDateTime(DateTime.Now));
        var (icon, set) = Picture(15);
        set(r.Code, r.Daylight);
        var row = Row(6 * K);
        switch (v)
        {
            case "sky":
                return WeatherConditionsCard();
            case "icon":
                return (icon, words);
            case "condition":
            {
                row.Children.Add(icon);
                var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                column.Children.Add(Line(Deg(r.Temperature), 12));
                column.Children.Add(Line(condition, 10.5, 0.6));
                row.Children.Add(column);
                return (row, words);
            }
            case "hours":
            {
                var hours = DockReplacementWeather.Hours(r.Hours, DateTime.Now).Take(3).ToList();
                if (hours.Count == 0) break;
                foreach (var h in hours)
                {
                    var (hi, hs) = Picture(12); hs(h.Code, h.Daylight);
                    row.Children.Add(new StackPanel { Width = 26 * K, VerticalAlignment = VerticalAlignment.Center, Children = { hi, Line(Deg(h.Temperature), 10.5) } });
                }
                return (row, string.Join(", ", hours.Select(h => $"{h.Time:t} {Deg(h.Temperature)}")));
            }
            case "range" when today is not null:
            {
                var (big, setBig) = Picture(30);
                setBig(r.Code, r.Daylight);
                row.Children.Add(big);
                var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                column.Children.Add(Line(Deg(r.Temperature), 18, 1, FontWeights.Bold));
                column.Children.Add(Line(Loc.T($"高 {Deg(today.High)} 低 {Deg(today.Low)}", $"H {Deg(today.High)} L {Deg(today.Low)}"), 10, 0.6));
                row.Children.Add(column);
                return (row, $"{words}, {Deg(today.High)} / {Deg(today.Low)}");
            }
            case "details" when today is not null:
            {
                row.Children.Add(icon);
                var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var top = Row(6 * K);
                top.Children.Add(Line(Deg(r.Temperature), 12));
                top.Children.Add(Line($"{Deg(today.Low)}…{Deg(today.High)}", 10.5, 0.6));
                column.Children.Add(top);
                var bottom = Row(4 * K);
                bottom.Children.Add(Line(WeatherText.Wind(r.WindSpeed, null, r.WindDirection, null, (Application.Current as App)?.Settings.Weather.Wind ?? WindUnit.Kmh) ?? "", 10.5, 0.6));
                bottom.Children.Add(MediaGlyph("", 9 * K, 0.6));
                bottom.Children.Add(Line($"{Math.Round(today.PrecipitationProbability ?? 0)}%", 10.5, 0.6));
                column.Children.Add(bottom);
                row.Children.Add(column);
                return (row, $"{words}, {Deg(today.Low)} – {Deg(today.High)}");
            }
            case "forecast":
            {
                var next = r.Days.Where(d => d.Date > DateOnly.FromDateTime(DateTime.Now)).Take(3).ToList();
                if (next.Count < 3) break;
                var nowColumn = Row(2 * K); nowColumn.Children.Add(icon); nowColumn.Children.Add(Line(Deg(r.Temperature), 10.5));
                row.Children.Add(nowColumn);
                row.Children.Add(new Rectangle { Width = 1, Height = 16 * K, Fill = _ink, Opacity = 0.25 });
                foreach (var d in next)
                {
                    var (di, ds) = Picture(12); ds(d.Code, true);
                    var line = Row(2 * K); line.Children.Add(di); line.Children.Add(Line(Deg(d.High), 10.5));
                    row.Children.Add(new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { Line(d.Date.ToDateTime(TimeOnly.MinValue).ToString("ddd", CultureInfo.CurrentCulture), 10, 0.6), line },
                    });
                }
                return (row, words);
            }
            case "sun":
            {
                if (P.SunNow(r.Days.Select(d => (d.Sunrise, d.Sunset)), DateTime.Now) is not { } sun) break;
                var canvas = new Canvas { Width = 28, Height = 16, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center };
                var amber = Frozen(Color.FromRgb(0xFF, 0x9F, 0x0A));
                Geometry Arc(double share)
                {
                    var (x, y) = P.SunPoint(share, 14, 13.5, 11);
                    var f = new PathFigure { StartPoint = new Point(3, 13.5) };
                    f.Segments.Add(new ArcSegment(new Point(x, y), new Size(11, 11), 0, false, SweepDirection.Clockwise, true));
                    return new PathGeometry([f]);
                }
                canvas.Children.Add(new System.Windows.Shapes.Line { X1 = 0.5, Y1 = 13.5, X2 = 27.5, Y2 = 13.5, Stroke = _ink, Opacity = 0.25, StrokeThickness = 1.5 });
                canvas.Children.Add(new System.Windows.Shapes.Path { Data = Arc(1), Stroke = _ink, Opacity = 0.25, StrokeThickness = 1.5 });
                if (sun.Share is { } share)
                {
                    canvas.Children.Add(new System.Windows.Shapes.Path { Data = Arc(share), Stroke = amber, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    var (x, y) = P.SunPoint(share, 14, 13.5, 11);
                    canvas.Children.Add(Placed(new Ellipse { Width = 5, Height = 5, Fill = amber }, x - 2.5, y - 2.5));
                }
                row.Children.Add(canvas);
                bool up = sun.Share is not null;
                row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Line(Short(sun.Rise), 11, up ? 0.45 : 1), Line(Short(sun.Set), 11, up ? 1 : 0.45) } });
                return (row, $"{Loc.T("日出", "Sunrise")} {Short(sun.Rise)}, {Loc.T("日落", "Sunset")} {Short(sun.Set)}");
            }
        }
        // A version with nothing to draw yet: the temperature, as Crest's falls back.
        row.Children.Add(icon);
        row.Children.Add(Line(Deg(r.Temperature), 13, 1, FontWeights.SemiBold));
        return (row, words);
    }

    // ---- Next event ----

    private (FrameworkElement?, string?) NextEventFace()
    {
        var now = DateTime.Now;
        if (EventsNow.FirstOrDefault(e => !e.AllDay && e.Start > now) is not { } next) return (null, null);
        var sources = (Application.Current as App)?.Settings.CalendarSources.ToDictionary(s => s.Id);
        string color = sources?.TryGetValue(next.Source, out var source) == true ? source.Color : CalendarFeed.Palette[0];
        string time = next.Start.Date == now.Date ? Short(next.Start) : next.Start.ToString("ddd ", CultureInfo.CurrentCulture) + Short(next.Start);
        string caption = P.EventCaption(next.Start, next.Title, time);
        var row = Row(6 * K);
        row.Children.Add(new Ellipse { Width = 8 * K, Height = 8 * K, Fill = Hex(color), VerticalAlignment = VerticalAlignment.Center });
        var text = Line(caption, 12); text.MaxWidth = P.TextMax * K; text.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(text);
        return (row, $"{Loc.T("下一个日程", "Next event")}: {caption}");
    }

    // ---- Next to-do ----

    private (FrameworkElement?, string?) TodoFace()
    {
        (int Done, int Count, string? Next) list;
        if (_sample) list = (2, 5, Loc.T("发送幻灯片", "Send the slides"));
        else
        {
            if (!Host.Agenda.Ready) return (null, null);
            // Today's list: what is still open, and what was done today.
            var todos = Host.Agenda.Book.Todos.Where(t => !t.Done || t.DoneAt?.Date == DateTime.Today).ToList();
            if (todos.Count == 0) return (null, null);
            list = (todos.Count(t => t.Done), todos.Count, todos.Where(t => !t.Done).OrderBy(t => t.Due ?? t.Day ?? DateOnly.MaxValue).ThenBy(t => t.Created).FirstOrDefault()?.Text);
        }
        var (done, count, nextText) = list;
        double share = P.TodoShare(done, count);
        double d = 16 * K;
        var ring = new Grid { Width = d, Height = d };
        ring.Children.Add(new Ellipse { Stroke = _ink, StrokeThickness = 2 * K, Opacity = 0.25 });
        if (share > 0) ring.Children.Add(Arc(d, 2 * K, share, _highContrast ? _ink : Green));
        var row = Row(6 * K);
        row.Children.Add(ring);
        var text = Line(nextText ?? Loc.T("全部完成", "All done"), 12, nextText is null ? 0.45 : 1);
        text.MaxWidth = P.TextMax * K; text.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(text);
        return (row, $"{nextText ?? Loc.T("全部完成", "All done")}, {Loc.T($"已完成 {done}/{count}", $"{done} of {count} done")}");
    }

    /// <summary>Next to-do's menu row: Done, disabled while there is none (Crest's TodoRow).</summary>
    public (string Header, Action? Click)[] TodoRows()
    {
        var next = NextTodo();
        return [(Loc.T("完成", "Done"), next is null ? null : () => Host.Agenda.Book.SetDone(next.Id, true, DateTime.Now))];
    }

    private AgendaTodo? NextTodo() =>
        Host.Agenda.Book.Todos.Where(t => !t.Done).OrderBy(t => t.Due ?? t.Day ?? DateOnly.MaxValue).ThenBy(t => t.Created).FirstOrDefault();

    /// <summary>The planner on today's note or events, as the island's calendar page shows them.</summary>
    public void OpenPlanner(string id, FrameworkElement element) =>
        Host.Agenda.Reveal(DateOnly.FromDateTime(DateTime.Now), id == "note" ? AgendaView.Note : AgendaView.Events, null, element);

    // ---- Note preview ----

    private string NoteText()
    {
        var notes = Host.Agenda.Book.Notes;
        var today = DateOnly.FromDateTime(DateTime.Now);
        return P.NoteLine(notes.TryGetValue(today, out var t) ? t : notes.Where(n => n.Key <= today).OrderByDescending(n => n.Key).Select(n => n.Value).FirstOrDefault(v => P.NoteLine(v).Length > 0));
    }

    private (FrameworkElement?, string?) NoteFace()
    {
        if ((_sample ? Loc.T("周五前回复 Ana", "Reply to Ana before Friday") : Host.Agenda.Ready ? NoteText() : null) is not { Length: > 0 } line) return (null, null);
        var row = Row(6 * K);
        var pencil = MediaGlyph("", 14 * K); pencil.Foreground = _highContrast ? _ink : Yellow;
        row.Children.Add(pencil);
        // One short line: the first words of the note, cut with an ellipsis; the panel holds the rest.
        var text = Line(line, 12); text.TextWrapping = TextWrapping.NoWrap; text.MaxWidth = 110 * K; text.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(text);
        return (row, line);
    }

    // ---- Keep awake ----

    private (FrameworkElement?, string?) AwakeFace()
    {
        // Off draws the same glyph at the same size as on, dimmed, so the widget does not change its look (or its width) with the state.
        if (!_sample && !QuickSystem.KeepingAwake) return (MediaGlyph("\uEC32", 15 * K, DockReplacementWindowsButtons.Dim), Loc.T("关", "Off"));
        var row = Row(4 * K);
        row.Children.Add(MediaGlyph("", 15 * K));
        string? left = _sample ? P.LeftMinutes(TimeSpan.FromMinutes(65)) : _awakeUntil is { } until ? P.LeftMinutes(until - DateTime.Now) : null;
        if (left is not null && Variant("keepawake") == "left") row.Children.Add(Line(left, 12));
        return (row, left is null ? Loc.T("开，直到关闭", "On until turned off") : Loc.T($"还剩 {left}", $"{left} left"));
    }

    /// <summary>Keep awake on for `minutes` (null: until turned off), or off; the bar's faces follow at once.</summary>
    public void SetAwake(bool on, int? minutes = null)
    {
        _awakeTimer?.Stop();
        _awakeUntil = on && minutes is { } m ? DateTime.Now.AddMinutes(m) : null;
        _awakeMinutes = on ? minutes : null;
        QuickSystem.SetKeepAwake(on);
        if (_awakeUntil is { } end)
        {
            _awakeTimer ??= new DispatcherTimer();
            _awakeTimer.Interval = end - DateTime.Now;
            // One handler at a time, and the end draws the faces again, so the icon goes dim with the awake state.
            _awakeTimer.Tick -= _awakeEnd;
            _awakeEnd = (_, _) => { _awakeTimer?.Stop(); _awakeUntil = null; QuickSystem.SetKeepAwake(false); Redraw(); };
            _awakeTimer.Tick += _awakeEnd;
            _awakeTimer.Start();
        }
        Redraw();
    }

    /// <summary>Keep awake's menu rows: its durations, Until turned off, then Off while it is on.</summary>
    public (string Header, Action? Click)[] AwakeRows()
    {
        bool on = QuickSystem.KeepingAwake;
        string Mark(bool check, string text) => check ? "✓ " + text : text;
        var rows = P.AwakeMinutes.Select(m => (Mark(on && _awakeMinutes == m, m < 60 ? Loc.T($"{m} 分钟", $"{m} min") : Loc.T($"{m / 60} 小时", $"{m / 60} h")), (Action?)(() => SetAwake(true, m)))).ToList();
        rows.Add((Mark(on && _awakeMinutes is null, Loc.T("直到关闭", "Until turned off")), () => SetAwake(true)));
        if (on) rows.Add((Loc.T("关", "Off"), () => SetAwake(false)));
        return [.. rows];
    }
}
