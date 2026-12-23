// Ported from BrimDeck (MoFeng2223/BrimDeck), renamed for DeckIsland.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Loc = DeckIsland.ModuleLocalization;
using UI = DeckIsland.ModuleUi;
using Soft = DeckIsland.ModuleMotion;
using PanelTheme = DeckIsland.ModuleTheme;

namespace DeckIsland.Timers;

internal sealed class TimerActivity(TimerWorkspace workspace) : IModuleActivity
{
    // Running takes the deck's row. Paused stays Active (so the Dock bar keeps the same session) but Passive, and the paused chip
    // (TimerPausedPart) sits beside the row. Waiting or finished lets go once the finish moment has passed.
    private bool OnDeck => workspace.Timer.Status is TimerStatus.Running or TimerStatus.Paused
        || workspace.Timer.Status is TimerStatus.Waiting or TimerStatus.Completed && Environment.TickCount64 < workspace.CompletedUntil;
    public ActivityState State
    {
        get
        {
            var t = workspace.Timer;
            bool stopwatch = t.Mode == TimerMode.Stopwatch;
            return new(OnDeck, t.Progress, stopwatch, TimerVisuals.Accent(t), workspace.Completion)
            {
                Passive = t.Status == TimerStatus.Paused,
                Seconds = stopwatch ? t.ElapsedSeconds : t.RemainingSeconds,
                Laps = t.Laps.Count,
                Rounds = workspace.Rounds,
            };
        }
    }
    public event Action? Changed { add => workspace.Changed += value; remove => workspace.Changed -= value; }
    public IModuleView CreateView(ModuleViewContext context, ActivityViewKind kind) => new TimerActivityView(workspace, context, kind);
}

internal sealed class TimerActivityView : Grid, IModuleView, IModuleLayoutView
{
    private readonly TimerWorkspace _workspace;
    private readonly ActivityViewKind _kind;
    private readonly ModuleViewContext _context;
    private RollingDigitsView _number = null!;
    private TextBlock? _caption, _mark;
    private FrameworkElement? _pauseIcon;
    private ModuleControlButton? _pause;
    private TimerRing? _dial;
    private TextBlock? _label;
    private StopwatchReadout? _watch;
    private CountdownTiles? _tiles;
    private bool _framed;
    private int _seenCompletion;
    private Grid? _row;
    private string _playbackKey = "";
    private double _scale = -1;
    public FrameworkElement Element => this;
    internal TimerActivityView(TimerWorkspace workspace, ModuleViewContext context, ActivityViewKind kind)
    {
        _workspace = workspace; _context = context; _kind = kind; _seenCompletion = workspace.Completion;
        if (kind == ActivityViewKind.Expanded)
        {
            var row = _row = new Grid(); row.ColumnDefinitions.Add(new() { Width = new GridLength(58) }); row.ColumnDefinitions.Add(new());
            _pause = new ModuleControlButton { Width = 46, Height = 46, Padding = new Thickness(0), AnimationsEnabled = Soft.Enabled };
            if (context.Owner.TryFindResource("ModuleControl") is Style style) _pause.Style = style;
            ToolTipService.SetIsEnabled(_pause, true);
            _pause.Click += (_, e) => { e.Handled = true; if (workspace.Timer.Running) workspace.Timer.Pause(); else workspace.Timer.Resume(); };
            // The pause control sits inside the session's dial, as on the page.
            _dial = new TimerRing(58, 3, _pause) { VerticalAlignment = VerticalAlignment.Center }; row.Children.Add(_dial);
            var details = TimerVisuals.Button(context.Owner, "", () => context.OpenPage(TimerModule.PageId), Loc.T("打开计时设置与记录", "Open timer settings and laps"));
            details.Height = 54; details.Padding = new Thickness(2, 0, 0, 0); details.HorizontalAlignment = HorizontalAlignment.Right;
            var group = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _caption = TimerVisuals.Text("", 12, "PanelSecondary"); _caption.TextAlignment = TextAlignment.Right; _caption.Margin = new Thickness(0, 0, 8, 0);
            _number = new RollingDigitsView(30); group.Children.Add(_caption); group.Children.Add(_number);
            // Calmer readouts for the fast-changing modes: stepped stopwatch figures and countdown tiles.
            _watch = new StopwatchReadout(26) { Visibility = Visibility.Collapsed }; _tiles = new CountdownTiles(18) { Visibility = Visibility.Collapsed };
            group.Children.Add(_watch); group.Children.Add(_tiles); details.Content = group;
            Unloaded += (_, _) => Frames(false);
            SetColumn(details, 1); row.Children.Add(details); Children.Add(row);
        }
        else { SetViewport(140, 24); Unloaded += (_, _) => Frames(false); }
        workspace.Changed += Refresh; Refresh();
    }
    public void SetViewport(double width, double height, double scale = 1)
    {
        if (_kind == ActivityViewKind.Expanded) return;
        scale = Math.Clamp(scale, .75, 2);
        if (_row is null || Math.Abs(_scale - scale) > .01)
        {
            Children.Clear(); _scale = scale;
            _row = new Grid { Height = 24 * scale };
            // A mini dial replaces the icon and the rail: progress around it, Ⅱ or ✓ inside when stopped.
            _mark = TimerVisuals.Text("✓", 8 * scale);
            // A drawn pause icon: the serif Ⅱ glyph sat off-centre in the ring.
            var bars = new Path { Fill = UI.Brush(UI.Primary), Data = Geometry.Parse("M 6,4 H 10 V 20 H 6 Z M 14,4 H 18 V 20 H 14 Z") };
            _pauseIcon = new Viewbox { Width = 9 * scale, Height = 9 * scale, Child = new Canvas { Width = 24, Height = 24, Children = { bars } }, Tag = bars };
            _dial = new TimerRing(19 * scale, Math.Max(1.5, 2.4 * scale), new Grid { Children = { _mark, _pauseIcon } }) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            _number = new RollingDigitsView(14 * scale) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            // Phase and session beside the dial, so the strip says what is being timed, not only how long.
            _label = new TextBlock { FontFamily = UI.PanelFont, FontSize = 11 * scale, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8 * scale, 0, 8 * scale, 0) };
            _row.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); _row.ColumnDefinitions.Add(new()); _row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            // The stopwatch steps its figures like the expanded readout; the dial already stands in for the glyph.
            _watch = new StopwatchReadout(14 * scale, glyph: false) { HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed };
            SetColumn(_label, 1); SetColumn(_number, 2); SetColumn(_watch, 2);
            _row.Children.Add(_dial); _row.Children.Add(_label); _row.Children.Add(_number); _row.Children.Add(_watch); Children.Add(_row);
        }
        _row.Width = Math.Max(1, width); Refresh();
    }
    public void SetViewport(ModuleViewport viewport)
    { if (_kind == ActivityViewKind.Expanded) { if (_row is not null) _row.Margin = new Thickness(viewport.HorizontalInset, 0, viewport.HorizontalInset, 0); } else SetViewport(viewport.Width, viewport.Height, viewport.ContentScale); }
    public void Refresh()
    {
        var timer = _workspace.Timer; bool done = Environment.TickCount64 < _workspace.CompletedUntil;
        string color = TimerVisuals.Accent(timer); _number.Foreground = UI.Brush(color);
        _number.MinimumTimeDigits = timer.Mode == TimerMode.Stopwatch ? 4 : TimerSession.Format(timer.DurationSeconds).Count(char.IsDigit);
        _number.Text = done && _kind == ActivityViewKind.Expanded ? "✓" : TimerVisuals.Time(timer);
        if (_caption is not null)
        {
            // Phase in its colour, detail beneath in the quiet text colour.
            string phase = done ? Loc.T("阶段完成", "Complete") : TimerVisuals.PhaseName(timer);
            string detail = done ? "" : timer.Status == TimerStatus.Paused ? Loc.T("已暂停", "Paused") : timer.Mode == TimerMode.Pomodoro ? TimerVisuals.SessionOf(timer) : "";
            if (_caption.Tag as string != phase + detail + color)
            {
                _caption.Tag = phase + detail + color; _caption.Inlines.Clear();
                _caption.Inlines.Add(new System.Windows.Documents.Run(phase) { Foreground = UI.Brush(color), FontWeight = FontWeights.SemiBold });
                if (detail.Length > 0) { _caption.Inlines.Add(new System.Windows.Documents.LineBreak()); _caption.Inlines.Add(new System.Windows.Documents.Run(detail)); }
            }
        }
        if (_pause is not null)
        {
            string key = timer.Running + color;
            if (_playbackKey != key)
            {
                _playbackKey = key;
                _pause.Content = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(23), Background = UI.Brush(TimerVisuals.Tint(color, 0x3D)), Child = TimerVisuals.Playback(timer.Running, color) };
            }
            _pause.AnimationsEnabled = Soft.Enabled; _pause.IsEnabled = timer.Status != TimerStatus.Completed;
            _pause.Background = UI.Brush(TimerVisuals.Tint(color, 0x3D));
            _pause.ToolTip = timer.Running ? Loc.T("暂停", "Pause") : Loc.T("继续", "Resume");
            System.Windows.Automation.AutomationProperties.SetName(_pause, (string)_pause.ToolTip);
        }
        if (_mark is not null)
        {
            bool finished = done || timer.Status == TimerStatus.Completed;
            _mark.Foreground = UI.Brush(color); _mark.Visibility = finished ? Visibility.Visible : Visibility.Hidden;
            if (_pauseIcon is not null)
            {
                _pauseIcon.Visibility = timer.Status == TimerStatus.Paused && !finished ? Visibility.Visible : Visibility.Hidden;
                if (_pauseIcon.Tag is Path bars) bars.Fill = UI.Brush(color);
            }
        }
        _dial?.Set(done ? 1 : TimerVisuals.RingFraction(timer), color, timer.Running && !done);
        if (_watch is not null)
        {
            bool watch = timer.Mode == TimerMode.Stopwatch, tiles = _tiles is not null && timer.Mode == TimerMode.Countdown && !done;
            _watch.Visibility = watch ? Visibility.Visible : Visibility.Collapsed;
            if (_tiles is not null) _tiles.Visibility = tiles ? Visibility.Visible : Visibility.Collapsed;
            _number.Visibility = watch || tiles ? Visibility.Collapsed : Visibility.Visible;
            if (watch) _watch.Show(timer.ElapsedSeconds, color);
            if (tiles) _tiles!.Show(timer.RemainingSeconds, color);
            Frames(watch && timer.Running && IsVisible);
        }
        if (_workspace.Completion != _seenCompletion) { _seenCompletion = _workspace.Completion; _dial?.Flash(); }
        if (_label is not null)
        {
            // Paused names what is paused: Focus or Break for a Pomodoro, the mode otherwise; the pause icon says the rest.
            string paused = timer.Mode != TimerMode.Pomodoro ? TimerVisuals.PhaseName(timer)
                : timer.Phase == TimerPhase.Focus ? Loc.T("专注", "Focus") : Loc.T("休息", "Break");
            _label.Text = done ? Loc.T("阶段完成", "Complete") : timer.Status == TimerStatus.Paused ? paused
                : TimerVisuals.PhaseName(timer) + (timer.Mode == TimerMode.Pomodoro ? " · " + TimerVisuals.SessionOf(timer) : "");
            _label.Foreground = UI.Brush(color);
        }
    }
    // Hundredths need every frame, not the 250 ms pulse; only while a visible stopwatch runs.
    private void Frames(bool on)
    {
        if (on == _framed) return;
        _framed = on;
        if (on) CompositionTarget.Rendering += OnFrame; else CompositionTarget.Rendering -= OnFrame;
    }
    private void OnFrame(object? sender, EventArgs e)
    {
        var timer = _workspace.Timer;
        if (!timer.Running || timer.Mode != TimerMode.Stopwatch || _watch is null) { Frames(false); return; }
        _watch.Show(timer.ElapsedSeconds, TimerVisuals.Accent(timer));
    }
    public void Dispose() { Frames(false); _workspace.Changed -= Refresh; Children.Clear(); }
}
