// Ported from BrimDeck (MoFeng2223/BrimDeck), renamed for DeckIsland.
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Loc = DeckIsland.ModuleLocalization;
using UI = DeckIsland.ModuleUi;
using Soft = DeckIsland.ModuleMotion;
using PanelTheme = DeckIsland.ModuleTheme;

namespace DeckIsland.Timers;

// A bounded page, not a scrolling form: one card with the dial on the left and, on the right, the phase,
// the mode's content and round controls. Values open one deliberate editing view instead of a stepper grid;
// everything else lives in Settings → Modules → Timers.
internal sealed class TimerPageView : Grid, IModuleView
{
    private readonly TimerWorkspace _workspace;
    private readonly Action _openSettings;
    private readonly FrameworkElement _owner;
    private readonly Action _showControls;
    private readonly Grid _surface = new(), _leaving = new() { IsHitTestVisible = false };
    private readonly PageHandover _handover;
    private readonly List<RollingStepper> _inputs = [];
    private readonly List<Button> _presets = [];
    private readonly List<LapRow> _lapLabels = [];
    private MiniAppsLayout _layout = MiniAppsLayout.For(480, 266);
    private TimerOptions? _renderedOptions;
    private TimerMode? _viewMode;
    private RollingDigitsView? _time;
    private TextBlock? _sub, _info, _phase;
    private TimerRing? _ring;
    private Grid? _lapRecords;
    private TextBlock? _lapPageLabel;
    private Button? _lapPrevious, _lapNext;
    private ModuleControlButton? _lapButton;
    private Border? _delta;
    private TextBlock? _cycleLeft;
    private CountdownTiles? _tiles;
    private TimerBorder? _border;
    private StopwatchReadout? _watch;
    private bool _framed;
    private bool _roomy, _vertical;
    private readonly List<(Border Fill, ScaleTransform Scale, bool Focus)> _cycle = [];
    private string _infoText = "", _lapKey = "", _key = "";
    private int _lapPage, _seenCompletion;
    private long _finishUntil;
    private const int FinishMilliseconds = 4000;
    private bool _building, _countdownEdit;
    private FieldSpec? _fieldEdit;
    private sealed record FieldSpec(string Id, string Label, int Value, int Min, int Max, Action<int> Set, string Short, string Unit);
    private sealed record LapRow(TextBlock Number, TextBlock Split, TextBlock Total, TextBlock Mark);

    internal TimerPageView(TimerWorkspace workspace, FrameworkElement owner, Action showControls, Action openSettings)
    {
        _workspace = workspace; _openSettings = openSettings;
        if (!workspace.Timer.Active) workspace.Options.ApplyDefaultMode(); _owner = owner; _showControls = showControls;
        Children.Add(_surface); Children.Add(_leaving); _handover = new(_leaving);
        SizeChanged += (_, _) => SetViewport(ActualWidth, ActualHeight);
        Unloaded += (_, _) => { _handover.Drop(); Frames(false); };
        _seenCompletion = workspace.Completion;
        workspace.Changed += Update;
    }
    public bool IsAdjusting => _inputs.Any(input => input.IsAdjusting);
    public void SetViewport(double width, double height, double scale = 1)
    {
        if (width <= 0 || height <= 0) return;
        var next = MiniAppsLayout.For(width, height);
        if (_lapPage > 0 && next.LapRows != _layout.LapRows) _lapPage = _lapPage * _layout.LapRows / next.LapRows;
        _layout = next; Update();
    }
    public bool CancelAdjustment()
    {
        bool cancelled = false;
        foreach (var input in _inputs) cancelled |= input.CancelAdjustment();
        if (_fieldEdit is not null || _countdownEdit)
        { _fieldEdit = null; _countdownEdit = false; _key = ""; Update(); return true; }
        return cancelled;
    }
    public FrameworkElement Element => this;
    public void Refresh() => Update();
    public void Dispose() { Frames(false); _workspace.Changed -= Update; _handover.Drop(); foreach (var input in _inputs) input.CancelAdjustment(); Children.Clear(); }

    internal void Update()
    {
        if (_building) return;
        var timer = _workspace.Timer; var options = _workspace.Options;
        if (!timer.Active) _lapPage = 0;
        if (!SamePreferences(options, _renderedOptions)) _key = "";
        _renderedOptions = options.Copy();
        var mode = timer.Active ? timer.Mode : options.Mode;
        if (_viewMode != mode || timer.Active) { _fieldEdit = null; _countdownEdit = false; }
        else if (_fieldEdit is not null) _fieldEdit = PomodoroSpecs().Append(LapLimitSpec()).FirstOrDefault(spec => spec.Id == _fieldEdit.Id);
        string key = $"{mode}/{timer.Status}/{timer.Phase}/{Loc.Language}/{Soft.Enabled}/{PanelTheme.Generation}/" +
            $"{string.Join(',', options.Modes)}/{_layout}/{_fieldEdit?.Id}/{_countdownEdit}";
        // Semantic brushes update in place; defer language/layout reconstruction while an editor owns input or IME.
        if (key != _key && !_inputs.Any(input => input.IsAdjusting))
        {
            _building = true;
            var drafts = _inputs.Select(input => (Label: (string)input.Tag, Draft: input.TakeDraft()))
                .Where(item => item.Draft is not null).ToDictionary(item => item.Label, item => item.Draft!);
            bool hadContent = _surface.Children.Count > 0;
            _handover.Hold(_surface); _inputs.Clear(); _presets.Clear(); _time = null; _sub = _info = _phase = null; _ring = null; _delta = null;
            _lapRecords = null; _lapPageLabel = null; _lapPrevious = _lapNext = null; _lapButton = null; _lapLabels.Clear(); _lapKey = ""; _cycle.Clear(); _cycleLeft = null; _tiles = null; _border = null; _watch = null; _roomy = false; _vertical = false;
            Build(mode); _viewMode = mode; _key = key;
            foreach (var input in _inputs)
                if (drafts.TryGetValue((string)input.Tag, out var draft)) input.RestoreDraft(draft);
            _building = false;
            _handover.Release(_surface, hadContent ? Handover.Morph : Handover.None);
        }
        // A phase or countdown just ended: swell the dial once and name what happens next for a few seconds.
        if (_workspace.Completion != _seenCompletion)
        {
            _seenCompletion = _workspace.Completion; _finishUntil = Environment.TickCount64 + FinishMilliseconds; _ring?.Flash();
        }
        string accent = AccentFor(timer);
        if (_time is not null)
        {
            _time.Text = timer.Active ? TimerVisuals.Time(timer) : mode switch
            { TimerMode.Countdown => TimerSession.Format(options.CountdownSeconds, true), TimerMode.Pomodoro => TimerSession.Format(options.FocusMinutes * 60), _ => "0:00" };
            _time.Foreground = UI.Brush(accent);
        }
        if (_sub is not null) _sub.Text = DialCaption(timer, mode);
        _tiles?.Show(timer.Active ? timer.RemainingSeconds : options.CountdownSeconds, accent);
        _watch?.Show(timer.Active ? timer.ElapsedSeconds : 0, accent);
        Frames(_watch is not null && timer.Running && IsVisible);
        _border?.Set(timer.Active ? TimerVisuals.RingFraction(timer) : 1, accent, !timer.Active);
        if (_phase is not null)
        {
            _phase.Text = !timer.Active ? mode == TimerMode.Pomodoro ? Loc.T("专注", "Focus") : TimerVisuals.ModeName(mode) : TimerVisuals.PhaseName(timer);
            _phase.Foreground = UI.Brush(accent);
        }
        _ring?.Set(timer.Active ? TimerVisuals.RingFraction(timer) : mode == TimerMode.Stopwatch ? 0 : 1, accent, timer.Running, !timer.Active);
        if (_info is not null)
        {
            _info.Text = _workspace.SaveWarning.Length > 0 ? _workspace.SaveWarning : _infoText;
            _info.ToolTip = _info.Text;
        }
        foreach (var preset in _presets)
        {
            int seconds = (int)preset.Tag;
            bool chosen = seconds == -1 ? !_presets.Any(other => (int)other.Tag == options.CountdownSeconds) : seconds == options.CountdownSeconds;
            bool card = preset.Content is StackPanel;
            // Cards are filled like the facts of a running timer; the chosen one takes the accent. Slim links stay outlined.
            preset.Background = chosen ? UI.Brush(TimerVisuals.Tint(accent, 0x2E)) : card ? UI.Brush(UI.FillSelected) : Brushes.Transparent;
            if (chosen && card) preset.BorderBrush = UI.Brush(TimerVisuals.Tint(accent, 0x99));
            else if (card) preset.BorderBrush = Brushes.Transparent;
            if (chosen) preset.Foreground = UI.Brush(accent); else preset.SetResourceReference(Control.ForegroundProperty, "PanelPrimary");
        }
        RefreshLaps();
        RefreshCycle(timer, accent);
    }

    private static string AccentFor(TimerSession timer) => timer.Active ? TimerVisuals.Accent(timer) : TimerVisuals.ThemeAccent;

    // The small line under the time inside the dial; updated on every tick.
    private string DialCaption(TimerSession timer, TimerMode mode)
    {
        if (!timer.Active) return Loc.T("准备就绪", "Ready");
        if (Environment.TickCount64 < _finishUntil)
            return timer.Status == TimerStatus.Completed ? Loc.T("时间到", "Time's up")
                : timer.Phase == TimerPhase.Focus ? Loc.T("开始专注", "Focus time") : Loc.T("休息一下", "Break time");
        if (timer.Status == TimerStatus.Paused) return Loc.T("已暂停", "Paused");
        if (timer.Status == TimerStatus.Completed) return Loc.T("已完成", "Done");
        if (mode == TimerMode.Pomodoro) return timer.Status == TimerStatus.Waiting ? Loc.T("休息结束", "Break over") : TimerVisuals.SessionOf(timer);
        if (mode == TimerMode.Countdown) return Loc.T("共 ", "of ") + TimerSession.Format(timer.DurationSeconds);
        var laps = timer.Laps;
        if (!timer.Options.StopwatchLaps || laps.Count == 0) return Loc.T("计时中", "Running");
        double split = timer.ElapsedSeconds - laps[^1].ElapsedSeconds;
        return Loc.T($"第 {laps.Count + 1} 段 · ", $"Lap {laps.Count + 1} · ") + TimerSession.Format(split);
    }

    private void Build(TimerMode mode)
    {
        _tight = false; var root = new Grid(); root.RowDefinitions.Add(new() { Height = new GridLength(_layout.Tabs) });
        root.RowDefinitions.Add(new() { Height = new GridLength(_layout.Gap) }); root.RowDefinitions.Add(new());
        _surface.Children.Add(root);
        root.Children.Add(Navigation(mode));
        var body = new Grid(); SetRow(body, 2); root.Children.Add(body);
        if (!_workspace.Options.Modes.Any())
        {
            var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            empty.Children.Add(Label(Loc.T("选择你需要的小组件", "Choose your widgets"), 14));
            empty.Children.Add(Action(Loc.T("打开小程序设置", "Open mini-app settings"), _openSettings));
            body.Children.Add(empty); return;
        }
        var card = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(_layout.Pad) };
        card.SetResourceReference(Border.BackgroundProperty, "PanelFill"); body.Children.Add(card);
        if (mode == TimerMode.Countdown && !_layout.Slim && _fieldEdit is null && !_countdownEdit && _layout.Ring >= 150) { _border = new TimerBorder(16); body.Children.Add(_border); }
        if (_fieldEdit is not null || _countdownEdit) { card.Child = Editor(); return; }
        card.Child = _layout.Slim ? SlimStage(mode) : mode == TimerMode.Countdown && _layout.Ring >= 150 && _layout.DetailHeight >= 250 ? CountdownStage(mode)
            : mode == TimerMode.Stopwatch && _layout.Ring >= 150 && _layout.DetailHeight >= 250 ? StopwatchStage(mode) : Stage(mode);
    }

    private FrameworkElement Navigation(TimerMode mode)
    {
        var navigation = new Grid(); navigation.ColumnDefinitions.Add(new()); navigation.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        if (_fieldEdit is not null || _countdownEdit)
        {
            // The whole pill goes back, not only the chevron.
            string name = _fieldEdit?.Label ?? Loc.T("设置倒计时", "Set countdown");
            var back = Action(Loc.T("返回 - ", "Back - ") + name, FinishEdit);
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var chevron = Label("‹", 18, "PanelPrimary"); chevron.Margin = new Thickness(0, -3, 8, 0); chevron.ToolTip = null; content.Children.Add(chevron);
            var title = Label(name, 13, "PanelPrimary"); title.FontWeight = FontWeights.SemiBold; title.ToolTip = null; content.Children.Add(title);
            back.Content = content; back.Height = _layout.Tabs; back.Padding = new Thickness(12, 0, 16, 0); back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Background = UI.Brush(UI.FillSelected);
            navigation.Children.Add(back); return navigation;
        }
        // One segmented control; the selected mode is the raised segment.
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var available in _workspace.Options.Modes)
        {
            var button = Action(TimerVisuals.ModeName(available), () =>
            {
                // A finished timer is only waiting to be dismissed: choosing another mode clears it.
                if (_workspace.Timer.Active && _workspace.Timer.Status != TimerStatus.Completed) return;
                if (_workspace.Timer.Active) _workspace.Timer.Stop();
                _workspace.Options.Mode = available; _lapPage = 0; SavePreferences();
            });
            button.Background = available == mode ? UI.Brush(UI.FillSelected) : Brushes.Transparent;
            button.SetResourceReference(Control.ForegroundProperty, available == mode ? "PanelPrimary" : "PanelSecondary");
            button.IsEnabled = !_workspace.Timer.Active || _workspace.Timer.Status == TimerStatus.Completed || available == mode;
            button.Height = _layout.Tabs - 4; tabs.Children.Add(button);
        }
        var segment = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, Child = tabs };
        segment.SetResourceReference(Border.BackgroundProperty, "PanelFill"); navigation.Children.Add(segment);
        return navigation;
    }

    // Wide enough for a dial: the dial on the left, header / content / controls on the right.
    private FrameworkElement Stage(TimerMode mode)
    {
        var timer = _workspace.Timer;
        var stage = new Grid();
        stage.ColumnDefinitions.Add(new() { Width = new GridLength(_layout.Ring) }); stage.ColumnDefinitions.Add(new() { Width = new GridLength(20) });
        stage.ColumnDefinitions.Add(new());
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        bool tiles = mode == TimerMode.Countdown && _layout.Ring >= 150;
        _time = tiles ? null : new RollingDigitsView(_layout.TimeSize) { HorizontalAlignment = HorizontalAlignment.Center };
        _sub = Label("", _layout.Ring >= 150 ? 12 : 11); _sub.MaxWidth = _layout.Ring * .7; _sub.Margin = new Thickness(0, tiles ? 10 : 2, 0, 0);
        _sub.HorizontalAlignment = HorizontalAlignment.Center; _sub.TextAlignment = TextAlignment.Center;
        if (_layout.Ring >= 150)
        {
            // The phase the dial is counting, above the time; the session or detail stays below it.
            _phase = Label("", 13, "PanelPrimary"); _phase.FontWeight = FontWeights.SemiBold; _phase.HorizontalAlignment = HorizontalAlignment.Center;
            _phase.Margin = new Thickness(0, 0, 0, 2); center.Children.Add(_phase);
        }
        if (tiles)
        {
            // The launch-countdown look: hours, minutes and seconds as tiles; the card's own border drains instead of a dial.
            _tiles = new CountdownTiles(Math.Clamp(_layout.Ring / 6.8, 16, 38)) { AlwaysHours = true, HorizontalAlignment = HorizontalAlignment.Center };
            center.Children.Add(_tiles); center.Children.Add(_sub);
            center.HorizontalAlignment = HorizontalAlignment.Center; center.VerticalAlignment = VerticalAlignment.Center; stage.Children.Add(center);
        }
        else
        {
            center.Children.Add(_time!); center.Children.Add(_sub);
            _ring = new TimerRing(_layout.Ring, Math.Clamp(_layout.Ring * .045, 4, 8), center) { VerticalAlignment = VerticalAlignment.Center };
            stage.Children.Add(_ring);
        }
        var column = new Grid(); SetColumn(column, 2); stage.Children.Add(column);
        column.RowDefinitions.Add(new() { Height = new GridLength(MiniAppsLayout.Header) });
        column.RowDefinitions.Add(new() { Height = new GridLength(MiniAppsLayout.RowGap) });
        column.RowDefinitions.Add(new());
        column.RowDefinitions.Add(new() { Height = new GridLength(MiniAppsLayout.RowGap) });
        double controlSize = CycleShown ? Math.Max(_layout.Controls, 64) : _layout.Controls;
        column.RowDefinitions.Add(new() { Height = new GridLength(controlSize) });
        column.Children.Add(Header(mode));
        var content = Content(mode); SetRow(content, 2); column.Children.Add(content);
        var controls = Controls(mode, controlSize); SetRow(controls, 4); column.Children.Add(controls);
        return stage;
    }

    // Tall enough for a stacked countdown: the tiles are the hero across the card with the controls right under them, then the choices or facts.
    private FrameworkElement CountdownStage(TimerMode mode)
    {
        var stage = new Grid(); _roomy = true;
        stage.RowDefinitions.Add(new()); stage.RowDefinitions.Add(new() { Height = GridLength.Auto });
        // Tiles on the left, big round controls on the right; the presets below get the room the controls gave up.
        double control = Math.Clamp(_layout.DetailHeight * .28, 60, 84), controlsWidth = control * 1.8 + 60;
        double hero = _layout.DetailHeight - 96 - 34;
        double size = Math.Clamp(Math.Min(hero / 2.2, (_layout.Width - 2 * _layout.Pad - controlsWidth - 40) / 9.8), 16, 72);
        // The label sits over the middle tile; the controls centre on the tiles, not on tiles and label together.
        var top = new Grid { VerticalAlignment = VerticalAlignment.Center };
        top.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); top.ColumnDefinitions.Add(new());
        top.RowDefinitions.Add(new() { Height = GridLength.Auto }); top.RowDefinitions.Add(new() { Height = GridLength.Auto });
        _phase = Label("", 15, "PanelPrimary"); _phase.FontWeight = FontWeights.SemiBold; _phase.HorizontalAlignment = HorizontalAlignment.Center; _phase.Margin = new Thickness(8, 0, 0, 12);
        top.Children.Add(_phase);
        _tiles = new CountdownTiles(size, 3, .25) { AlwaysHours = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0) };
        SetRow(_tiles, 1); top.Children.Add(_tiles);
        var controls = Controls(mode, control); controls.HorizontalAlignment = HorizontalAlignment.Center; controls.VerticalAlignment = VerticalAlignment.Center;
        SetRow(controls, 1); SetColumn(controls, 1); top.Children.Add(controls); stage.Children.Add(top);
        var content = Content(mode); content.Margin = new Thickness(0, 14, 0, 0); SetRow(content, 1); stage.Children.Add(content);
        return stage;
    }

    // Tall enough for a split stopwatch: the readout and controls on the left; on the right the settings before a run, the laps during one.
    private FrameworkElement StopwatchStage(TimerMode mode)
    {
        var timer = _workspace.Timer; var stage = new Grid(); _roomy = true; _vertical = true;
        stage.ColumnDefinitions.Add(new() { Width = new GridLength(1.15, GridUnitType.Star) }); stage.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        double control = Math.Clamp(_layout.DetailHeight * .2, 52, 68);
        double size = Math.Clamp(Math.Min((_layout.Width - 2 * _layout.Pad) * .55 / 5, _layout.DetailHeight * .24), 32, 72);
        var hero = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var heading = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        _phase = Label("", 15, "PanelPrimary"); _phase.FontWeight = FontWeights.SemiBold; heading.Children.Add(_phase);
        if (timer.Active) { _delta = DeltaPill(); _delta.Margin = new Thickness(12, 0, 0, 0); heading.Children.Add(_delta); }
        _watch = new StopwatchReadout(size) { HorizontalAlignment = HorizontalAlignment.Center };
        var controls = Controls(mode, control); controls.Margin = new Thickness(0, 18, 0, 0); controls.HorizontalAlignment = HorizontalAlignment.Center;
        hero.Children.Add(heading); hero.Children.Add(_watch); hero.Children.Add(controls); stage.Children.Add(hero);
        FrameworkElement right;
        if (timer.Active && timer.Options.StopwatchLaps)
        {
            // Rows the column has left under the header and above the pager.
            var column = new Grid(); column.RowDefinitions.Add(new()); column.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var table = LapTable(true, Math.Clamp((int)((_layout.DetailHeight - 30 - 52) / 32), 1, 12));
            var pager = Pager(); pager.HorizontalAlignment = HorizontalAlignment.Right; pager.Margin = new Thickness(0, 6, 0, 0); SetRow(pager, 1);
            column.Children.Add(table); column.Children.Add(pager); right = column;
        }
        else if (timer.Active) { right = Label(Loc.T("分段记录已关闭", "Lap recording off"), 14); right.HorizontalAlignment = HorizontalAlignment.Center; right.VerticalAlignment = VerticalAlignment.Center; }
        else right = Content(mode);
        right.Margin = new Thickness(18, 0, 0, 0); SetColumn(right, 1); stage.Children.Add(right);
        return stage;
    }

    // The latest lap against the one before it, as in a timing tower; RefreshLaps fills it.
    private Border DeltaPill() => new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Child = new TextBlock { FontFamily = UI.PanelFont, FontSize = 12, FontWeight = FontWeights.SemiBold } };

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
        if (_watch is null || !timer.Running || timer.Mode != TimerMode.Stopwatch) { Frames(false); return; }
        _watch.Show(timer.ElapsedSeconds, AccentFor(timer));
    }

    // Too short for a dial: mini dial, time, phase and controls share a row; one line of content below.
    private FrameworkElement SlimStage(TimerMode mode)
    {
        var stage = new Grid();
        stage.RowDefinitions.Add(new() { Height = new GridLength(MiniAppsLayout.SlimRow) });
        stage.RowDefinitions.Add(new() { Height = new GridLength(_layout.Gap) }); stage.RowDefinitions.Add(new());
        var row = new Grid();
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            row.ColumnDefinitions.Add(new() { Width = width });
        _ring = new TimerRing(22, 3) { VerticalAlignment = VerticalAlignment.Center }; row.Children.Add(_ring);
        _time = new RollingDigitsView(_layout.TimeSize) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
        SetColumn(_time, 1); row.Children.Add(_time);
        var chip = PhaseChip(mode, 10); SetColumn(chip, 2); row.Children.Add(chip);
        var controls = Controls(mode, MiniAppsLayout.SlimRow); SetColumn(controls, 4); row.Children.Add(controls);
        stage.Children.Add(row);
        // With no room for a second line, the row sits in the middle of the card rather than at its top.
        if (_layout.Content < 22) { stage.RowDefinitions[2].Height = new GridLength(0); stage.RowDefinitions[1].Height = new GridLength(0); stage.VerticalAlignment = VerticalAlignment.Center; }
        else
        {
            var content = Content(mode); SetRow(content, 2); stage.Children.Add(content);
        }
        return stage;
    }

    private Border PhaseChip(TimerMode mode, double size = 11)
    {
        var timer = _workspace.Timer;
        string text = !timer.Active ? mode == TimerMode.Pomodoro ? Loc.T("专注", "Focus") : TimerVisuals.ModeName(mode)
            : TimerVisuals.PhaseName(timer) + (timer.Status == TimerStatus.Completed ? " ✓" : "");
        return TimerVisuals.Chip(text, AccentFor(timer), timer.Running, size);
    }

    private FrameworkElement Header(TimerMode mode)
    {
        var timer = _workspace.Timer; var o = timer.Active ? timer.Options : _workspace.Options;
        var header = new Grid(); header.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); header.ColumnDefinitions.Add(new());
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        // With a roomy dial the phase is written inside it, so the header keeps only the session dots.
        if (_layout.Ring < 150) left.Children.Add(PhaseChip(mode));
        if (mode == TimerMode.Pomodoro) { var dots = SessionDots(o); if (_layout.Ring >= 150) dots.Margin = new Thickness(0); left.Children.Add(dots); }
        header.Children.Add(left);
        if (mode == TimerMode.Stopwatch && timer.Active)
        {
            // The latest lap against the one before it, as in a timing tower; RefreshLaps fills it.
            _delta = DeltaPill();
            SetColumn(_delta, 1); header.Children.Add(_delta); return header;
        }
        // A running countdown already lists its end time in the facts below.
        // A running countdown lists its end time in the facts; an idle cycle plan states its own length.
        _infoText = mode == TimerMode.Countdown && timer.Active || mode == TimerMode.Pomodoro && !timer.Active && CycleShown ? "" : Info(mode, o);
        _info = Label(_infoText, Small(11)); _info.HorizontalAlignment = HorizontalAlignment.Right; _info.Margin = new Thickness(12, 0, 0, 0);
        SetColumn(_info, 1); header.Children.Add(_info);
        return header;
    }

    private string Info(TimerMode mode, TimerOptions o)
    {
        var timer = _workspace.Timer; string min = Loc.T("分", "min");
        if (mode == TimerMode.Pomodoro)
        {
            if (!timer.Active)
            {
                int cycle = o.Rounds * o.FocusMinutes + Math.Max(0, o.Rounds - 1) * o.ShortBreakMinutes + o.LongBreakMinutes;
                return Loc.T("完整一轮 ", "Full cycle ") + (cycle >= 60 ? $"{cycle / 60} {Loc.T("小时", "h")} {cycle % 60:00} {min}" : $"{cycle} {min}");
            }
            bool focusing = timer.Phase == TimerPhase.Focus && timer.Status != TimerStatus.Waiting;
            bool longNext = focusing && (TimerVisuals.CycleDone(timer) + 1) % o.Rounds == 0;
            string next = !focusing ? $"{Loc.T("专注", "Focus")} · {o.FocusMinutes} {min}"
                : longNext ? $"{Loc.T("长休息", "Long break")} · {o.LongBreakMinutes} {min}" : $"{Loc.T("短休息", "Short break")} · {o.ShortBreakMinutes} {min}";
            return Loc.T("接下来 · ", "Up next · ") + next;
        }
        if (mode == TimerMode.Countdown)
            return !timer.Active ? Loc.T("选择时长后开始", "Pick a duration, then start")
                : timer.Status == TimerStatus.Completed ? Loc.T("计时完成", "Time's up") : timer.Running ? Loc.T("结束于 ", "Ends at ") + EndsAt(timer) : Loc.T("已暂停", "Paused");
        return o.StopwatchLaps ? Loc.T($"分段已开启 · 最多 {o.StopwatchLapLimit} 段", $"Laps on · up to {o.StopwatchLapLimit}") : Loc.T("分段记录已关闭", "Lap recording off");
    }

    private static string EndsAt(TimerSession timer) => timer.Running
        ? DateTime.Now.AddSeconds(timer.RemainingSeconds).ToString("t", CultureInfo.CurrentCulture) : "—";

    private FrameworkElement SessionDots(TimerOptions o)
    {
        var timer = _workspace.Timer; string accent = AccentFor(timer);
        int done = timer.Active ? TimerVisuals.CycleDone(timer) : 0;
        bool current = timer.Active && timer.Phase == TimerPhase.Focus && timer.Status != TimerStatus.Waiting;
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        for (int at = 0; at < o.Rounds; at++)
        {
            var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 5, 0), Tag = "session-dot" };
            if (at < done) dot.Fill = UI.Brush(accent);
            else if (at == done && current) { dot.Fill = UI.Brush(TimerVisuals.Tint(accent)); dot.Stroke = UI.Brush(accent); dot.StrokeThickness = 1.5; }
            else dot.SetResourceReference(Shape.FillProperty, "PanelTrack");
            dots.Children.Add(dot);
        }
        AutomationProperties.SetName(dots, Loc.T($"本轮已完成 {done}/{o.Rounds}", $"{done} of {o.Rounds} sessions done this cycle"));
        return dots;
    }

    private FrameworkElement Controls(TimerMode mode, double size)
    {
        var timer = _workspace.Timer; string accent = AccentFor(timer);
        double small = _layout.Slim ? size : Math.Round(size * .76);
        var row = new Grid(); row.ColumnDefinitions.Add(new()); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        void Add(FrameworkElement button) { button.Margin = new Thickness(buttons.Children.Count == 0 ? 0 : 8, 0, 0, 0); buttons.Children.Add(button); }
        if (!timer.Active)
            Add(TimerVisuals.RoundButton(_owner, TimerVisuals.PlayGlyph, Loc.T("开始", "Start"), Start, size, accent));
        else
        {
            if (timer.Status == TimerStatus.Completed)
                Add(TimerVisuals.RoundButton(_owner, TimerVisuals.ResetGlyph, Loc.T("重新开始", "Restart"), () => { timer.Stop(); Start(); }, size, accent));
            else
            {
                var (glyph, label) = timer.Running ? (TimerVisuals.PauseGlyph, Loc.T("暂停", "Pause"))
                    : timer.Status == TimerStatus.Waiting ? (TimerVisuals.PlayGlyph, Loc.T("下一轮", "Next focus")) : (TimerVisuals.PlayGlyph, Loc.T("继续", "Resume"));
                Add(TimerVisuals.RoundButton(_owner, glyph, label, () => { if (timer.Running) timer.Pause(); else timer.Resume(); }, size, accent));
            }
            if (mode == TimerMode.Stopwatch)
            {
                if (timer.Options.StopwatchLaps)
                {
                    _lapButton = TimerVisuals.RoundButton(_owner, TimerVisuals.LapGlyph, Loc.T("计次", "Lap"), () => { _lapPage = 0; timer.Lap(); }, small, accent);
                    _lapButton.IsEnabled = timer.CanLap; Add(_lapButton);
                }
                if (!_layout.Slim) Add(TimerVisuals.RoundButton(_owner, TimerVisuals.ResetGlyph, Loc.T("重置", "Reset"), () => { _lapPage = 0; timer.ResetStopwatch(); }, small));
            }
            Add(TimerVisuals.RoundButton(_owner, TimerVisuals.StopGlyph, Loc.T("结束", "End"), timer.Stop, small));
        }
        row.Children.Add(buttons);
        if (mode == TimerMode.Pomodoro && timer.Active && !_layout.Slim)
        {
            // Skip sits apart from play/pause on the right, so it is not pressed by accident.
            string next = timer.Phase == TimerPhase.Focus && timer.Status != TimerStatus.Waiting ? Loc.T("跳到休息", "Skip to break") : Loc.T("跳到专注", "Skip to focus");
            var skip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var words = Label(next, Small(11)); words.Margin = new Thickness(0, 0, 8, 0); skip.Children.Add(words);
            skip.Children.Add(TimerVisuals.RoundButton(_owner, TimerVisuals.NextGlyph, next, timer.Skip, small));
            SetColumn(skip, 1); row.Children.Add(skip);
        }
        if (mode == TimerMode.Stopwatch && timer.Active && !_layout.Slim && !_roomy)
        {
            var pager = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var previous = _lapPrevious = Action(Loc.T("较新记录", "Newer laps"), () => { _lapPage--; Update(); }, "‹");
            var next = _lapNext = Action(Loc.T("较早记录", "Older laps"), () => { _lapPage++; Update(); }, "›");
            foreach (var button in new[] { previous, next }) { button.Height = 26; button.Width = 26; button.Padding = new Thickness(0); }
            _lapPageLabel = Label("1/1", 10); _lapPageLabel.Margin = new Thickness(4, 0, 4, 0);
            pager.Children.Add(previous); pager.Children.Add(_lapPageLabel); pager.Children.Add(next);
            pager.Margin = new Thickness(28, 0, 0, 0); SetColumn(pager, 1); row.Children.Add(pager);
        }
        return row;
    }

    // The lap pager: newer / page / older, sized for a finger as well as a pointer.
    private StackPanel Pager()
    {
        var pager = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var previous = _lapPrevious = Action(Loc.T("较新记录", "Newer laps"), () => { _lapPage--; Update(); }, "‹");
        var next = _lapNext = Action(Loc.T("较早记录", "Older laps"), () => { _lapPage++; Update(); }, "›");
        foreach (var button in new[] { previous, next }) { button.Height = 36; button.Width = 44; button.Padding = new Thickness(0); button.FontSize = 20; }
        _lapPageLabel = Label("1/1", 14); _lapPageLabel.Margin = new Thickness(10, 0, 10, 0);
        pager.Children.Add(previous); pager.Children.Add(_lapPageLabel); pager.Children.Add(next);
        return pager;
    }

    private FrameworkElement Content(TimerMode mode)
    {
        var timer = _workspace.Timer; var o = timer.Active ? timer.Options : _workspace.Options; string min = Loc.T("分", "min");
        if (_layout.Slim && (mode != TimerMode.Stopwatch || !timer.Active))
        {
            // One line: the same choices as the wide card, as compact links.
            if (!timer.Active && mode == TimerMode.Pomodoro) return ChipRow(PomodoroSpecs().Select(spec => ($"{spec.Short} {spec.Value}", spec.Label, (Action)(() => { _fieldEdit = spec; Update(); }))));
            if (!timer.Active && mode == TimerMode.Countdown) return CountdownChoices(true);
            var line = Label(Info(mode, o), 11); line.HorizontalAlignment = HorizontalAlignment.Left; return line;
        }
        if (!timer.Active) return mode switch
        {
            TimerMode.Pomodoro => WithCycle(ValueChips(PomodoroSpecs().Select(spec => (spec.Short, $"{spec.Value} {spec.Unit}", spec.Label, (Action)(() => { _fieldEdit = spec; Update(); })))), o),
            TimerMode.Countdown => CountdownChoices(false),
            _ => ValueChips([(Loc.T("分段记录", "Laps"), o.StopwatchLaps ? Loc.T("开启", "On") : Loc.T("关闭", "Off"), Loc.T("开关分段记录", "Turn lap recording on or off"),
                    () => { _workspace.Options.StopwatchLaps = !_workspace.Options.StopwatchLaps; _key = ""; SavePreferences(); }),
                (Loc.T("记录上限", "Lap limit"), o.StopwatchLapLimit.ToString(), Loc.T("修改记录上限", "Change the lap limit"), () => { _fieldEdit = LapLimitSpec(); Update(); }),
                (Loc.T("精度", "Precision"), o.StopwatchHundredths ? "0.01 s" : "1 s", Loc.T("切换精度", "Switch precision"),
                    () => { _workspace.Options.StopwatchHundredths = !_workspace.Options.StopwatchHundredths; _key = ""; SavePreferences(); })])
        };
        if (mode == TimerMode.Pomodoro && CycleShown) return WithCycle(Facts((Loc.T("已完成", "Completed"), timer.CompletedFocus.ToString()), (Loc.T("本阶段结束", "Phase ends"), EndsAt(timer)),
                (Loc.T("休息", "Breaks"), $"{o.ShortBreakMinutes} / {o.LongBreakMinutes} {min}")), o);
        return mode switch
        {
            TimerMode.Pomodoro => Facts((Loc.T("已完成", "Completed"), timer.CompletedFocus.ToString()), (Loc.T("本阶段结束", "Phase ends"), EndsAt(timer)),
                (Loc.T("休息", "Breaks"), $"{o.ShortBreakMinutes} / {o.LongBreakMinutes} {min}")),
            TimerMode.Countdown => Facts((Loc.T("总时长", "Duration"), TimerSession.Format(o.CountdownSeconds)), (Loc.T("结束于", "Ends at"), EndsAt(timer)),
                (Loc.T("状态", "Status"), timer.Status == TimerStatus.Completed ? Loc.T("已完成", "Done") : timer.Running ? Loc.T("进行中", "Running") : Loc.T("已暂停", "Paused"))),
            _ => LapTable()
        };
    }

    // Tall cards show the whole cycle as a bar of phases sized by their minutes; short ones skip it.
    // The height the choice and fact tiles size themselves by. The stacked countdown keeps them small so the tiles and controls can be large.
    private bool _tight;
    private double ContentRoom => _roomy ? 150 : _tight ? 44 : _layout.Content;
    private bool CycleShown => !_layout.Slim && _layout.Content >= 96;
    // Secondary text on a wide card: a few points larger, so captions read at arm's length.
    private double Small(double size) => CycleShown ? size + 3 : size;
    private FrameworkElement WithCycle(FrameworkElement top, TimerOptions o)
    {
        if (!CycleShown) return top;
        var grid = new Grid(); grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new());
        top.VerticalAlignment = VerticalAlignment.Top; grid.Children.Add(top);
        // The plan sits in the middle of the room left, so the column reads as evenly spaced bands.
        var plan = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; SetRow(plan, 1); grid.Children.Add(plan);
        var caption = new Grid(); caption.ColumnDefinitions.Add(new()); caption.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var name = Label(_workspace.Timer.Active ? Loc.T("本轮进度", "Cycle progress") : Loc.T("本轮计划", "Cycle plan"), Small(10), "PanelTertiary"); name.HorizontalAlignment = HorizontalAlignment.Left;
        _cycleLeft = Label("", Small(11)); _cycleLeft.HorizontalAlignment = HorizontalAlignment.Right; SetColumn(_cycleLeft, 1);
        caption.Children.Add(name); caption.Children.Add(_cycleLeft); plan.Children.Add(caption);
        var bar = new Grid { Height = 8, Margin = new Thickness(-1.5, 6, -1.5, 0) };
        foreach (var (phase, minutes) in CycleSegments(o))
        {
            bar.ColumnDefinitions.Add(new() { Width = new GridLength(Math.Max(1, minutes), GridUnitType.Star) });
            var cell = new Grid { Margin = new Thickness(1.5, 0, 1.5, 0) }; SetColumn(cell, bar.ColumnDefinitions.Count - 1);
            var track = new Border { CornerRadius = new CornerRadius(4) }; track.SetResourceReference(Border.BackgroundProperty, "PanelTrack");
            var scale = new ScaleTransform(0, 1);
            var fill = new Border { CornerRadius = new CornerRadius(4), RenderTransform = scale, RenderTransformOrigin = new Point(0, .5) };
            cell.Children.Add(track); cell.Children.Add(fill); bar.Children.Add(cell);
            _cycle.Add((fill, scale, phase == TimerPhase.Focus));
        }
        plan.Children.Add(bar);
        var legend = Label(Loc.T($"{o.Rounds} 轮专注 · 中间短休息 · 最后长休息", $"{o.Rounds} focus sessions · short breaks between · long break to finish"), Small(10), "PanelTertiary");
        legend.HorizontalAlignment = HorizontalAlignment.Left; legend.Margin = new Thickness(0, 6, 0, 0); plan.Children.Add(legend);
        return grid;
    }
    private static List<(TimerPhase Phase, int Minutes)> CycleSegments(TimerOptions o) => Enumerable.Range(0, Math.Max(1, o.Rounds))
        .SelectMany(at => new[] { (TimerPhase.Focus, o.FocusMinutes), at < o.Rounds - 1 ? (TimerPhase.ShortBreak, o.ShortBreakMinutes) : (TimerPhase.LongBreak, o.LongBreakMinutes) }).ToList();
    // Per tick: finished phases full, the current one filled to its progress, later ones empty.
    private void RefreshCycle(TimerSession timer, string accent)
    {
        if (_cycle.Count == 0) return;
        var o = timer.Active ? timer.Options : _workspace.Options; var segments = CycleSegments(o); string min = Loc.T("分", "min");
        if (!timer.Active)
        {
            // The plan: focus blocks in a soft accent, breaks as gaps of track.
            foreach (var (fill, scale, focus) in _cycle) { fill.Background = UI.Brush(TimerVisuals.Tint(accent, 0x66)); scale.ScaleX = focus ? 1 : 0; }
            int total = segments.Sum(segment => segment.Minutes);
            if (_cycleLeft is not null) _cycleLeft.Text = Loc.T("完整一轮 ", "Full cycle ") + (total >= 60 ? $"{total / 60} {Loc.T("小时", "h")} {total % 60:00} {min}" : $"{total} {min}");
            return;
        }
        int done = TimerVisuals.CycleDone(timer);
        bool focusing = timer.Phase == TimerPhase.Focus && timer.Status != TimerStatus.Waiting;
        int at = Math.Clamp(focusing ? 2 * done : 2 * done - 1, 0, _cycle.Count - 1);
        double part = timer.Status == TimerStatus.Waiting ? 1 : timer.Progress;
        for (int i = 0; i < _cycle.Count; i++)
        {
            var (fill, scale, focus) = _cycle[i];
            fill.Background = UI.Brush(focus ? accent : TimerVisuals.Tint(accent, 0x99));
            scale.ScaleX = i < at ? 1 : i == at ? part : 0;
        }
        double left = (timer.Status == TimerStatus.Waiting ? 0 : timer.RemainingSeconds) + segments.Skip(at + 1).Sum(segment => segment.Minutes * 60.0);
        if (_cycleLeft is not null)
            _cycleLeft.Text = Loc.T("剩余 ", "Left ") + TimerSession.Format(left) + (timer.Running ? Loc.T(" · 结束于 ", " · ends ") + DateTime.Now.AddSeconds(left).ToString("t", CultureInfo.CurrentCulture) : "");
    }

    // Value chips: a quiet label over the value; each opens its editor (or Settings).
    private FrameworkElement ValueChips(IEnumerable<(string Label, string Value, string Name, Action Open)> items)
    {
        var list = items.ToList();
        var grid = _vertical ? new UniformGrid { Columns = 1, Rows = list.Count, VerticalAlignment = VerticalAlignment.Center } : new UniformGrid { Rows = 1, Columns = list.Count, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (label, value, name, open) in list)
        {
            var chip = Outlined(Action(name, open), Pair(label, value));
            if (_vertical) chip.Margin = new Thickness(0, 0, 0, 8);
            grid.Children.Add(chip);
        }
        return grid;
    }
    // A quiet label with its value: stacked when there is room, on one line when the card is short.
    // Chips and facts share it, so idle and running pages keep the same rhythm.
    private StackPanel Pair(string label, string value)
    {
        bool inline = ContentRoom < 40;
        var pair = new StackPanel { Orientation = inline ? Orientation.Horizontal : Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var caption = Label(label, inline ? 11 : ContentRoom >= 140 ? 13 : Small(10), "PanelTertiary"); caption.HorizontalAlignment = HorizontalAlignment.Center; caption.VerticalAlignment = VerticalAlignment.Center;
        var figure = Label(value, inline ? 12 : ContentRoom < 48 ? 13 : ContentRoom >= 140 ? 20 : Small(15), "PanelPrimary"); figure.HorizontalAlignment = HorizontalAlignment.Center;
        figure.FontWeight = FontWeights.SemiBold; figure.VerticalAlignment = VerticalAlignment.Center; caption.TextTrimming = TextTrimming.CharacterEllipsis;
        if (inline) figure.Margin = new Thickness(6, 0, 0, 0);
        pair.Children.Add(caption); pair.Children.Add(figure); return pair;
    }
    private FrameworkElement ChipRow(IEnumerable<(string Text, string Name, Action Open)> items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (text, name, open) in items)
        {
            var button = Outlined(Action(name, open), Label(text, 11, "PanelPrimary")); button.Height = 22; button.Padding = new Thickness(8, 0, 8, 0);
            button.HorizontalAlignment = HorizontalAlignment.Left; row.Children.Add(button);
        }
        return row;
    }
    private Button Outlined(Button button, UIElement content)
    {
        double air = ContentRoom < 40 ? 3 : ContentRoom < 48 ? 2 : ContentRoom >= 140 ? 9 : 5;
        button.Content = content; button.Height = double.NaN; button.Padding = new Thickness(10, air, 10, air); button.Margin = new Thickness(0, 0, 6, 0);
        button.HorizontalAlignment = HorizontalAlignment.Stretch; button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.SetResourceReference(Control.BorderBrushProperty, "PanelTrack"); return button;
    }

    // Slim pages: the duration and the presets as one line of links; roomy pages use CountdownTiles.
    private FrameworkElement CountdownChoices(bool compact)
    {
        if (!compact) return CountdownTiles();
        var o = _workspace.Options;
        var row = new Grid { VerticalAlignment = VerticalAlignment.Center }; row.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new());
        var duration = Outlined(Action(Loc.T("设置时长", "Set duration"), () => { _countdownEdit = true; Update(); }), Label(TimerSession.Format(o.CountdownSeconds, true), 11, "PanelPrimary"));
        duration.Height = 22; duration.Padding = new Thickness(8, 0, 8, 0); row.Children.Add(duration);
        var presets = new UniformGrid { Rows = 1, Columns = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        foreach (int minutes in new[] { 1, 5, 10, 25 })
        {
            var button = Action($"{minutes} " + Loc.T("分", "min"), () => { _workspace.Options.CountdownSeconds = minutes * 60; SavePreferences(); });
            // Tag holds the preset's seconds; Update marks the one matching the current duration.
            button.Height = 22; button.Padding = new Thickness(6, 0, 6, 0); button.Margin = new Thickness(0, 0, 4, 0); button.Tag = minutes * 60;
            button.HorizontalAlignment = HorizontalAlignment.Stretch; button.SetResourceReference(Control.BorderBrushProperty, "PanelTrack");
            presets.Children.Add(button); _presets.Add(button);
        }
        SetColumn(presets, 1); row.Children.Add(presets);
        return row;
    }

    // Roomy pages: the duration and the four presets as equal tiles, like the Pomodoro settings; the chosen preset is outlined in the accent.
    private FrameworkElement CountdownTiles()
    {
        var o = _workspace.Options;
        var grid = new UniformGrid { Rows = 1, Columns = 4, VerticalAlignment = VerticalAlignment.Top };
        // The first card is the custom length and opens the editor; it holds the chosen time when no preset matches it.
        var custom = Outlined(Action(Loc.T("自定义时长", "Custom duration"), () => { _countdownEdit = true; Update(); }), Pair(Loc.T("自定义", "Custom"), TimerSession.Format(o.CountdownSeconds, true)));
        custom.Tag = -1; _presets.Add(custom); grid.Children.Add(custom);
        foreach (int minutes in new[] { 5, 10, 25 })
        {
            var tile = Outlined(Action($"{minutes} " + Loc.T("分", "min"), () => { _workspace.Options.CountdownSeconds = minutes * 60; SavePreferences(); }),
                Pair(Loc.T("预设", "Preset"), $"{minutes} " + Loc.T("分", "min")));
            // Tag holds the preset's seconds; Update marks the one matching the current duration.
            tile.Tag = minutes * 60; _presets.Add(tile); grid.Children.Add(tile);
        }
        return grid;
    }

    // Label-over-value facts in one row, the shared read-only summary of a running timer.
    private UniformGrid Facts(params (string Label, string Value)[] facts)
    {
        var grid = new UniformGrid { Columns = facts.Length, Rows = 1, VerticalAlignment = VerticalAlignment.Center };
        // The same tile as the idle chips, filled instead of outlined because it is read-only.
        double air = ContentRoom < 40 ? 3 : ContentRoom < 48 ? 2 : ContentRoom >= 140 ? 9 : 5;
        foreach (var (label, value) in facts)
        {
            var tile = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, air, 10, air), Margin = new Thickness(0, 0, 6, 0), Child = Pair(label, value) };
            tile.SetResourceReference(Border.BackgroundProperty, "PanelFillSelected"); grid.Children.Add(tile);
        }
        return grid;
    }

    private Grid LapGrid()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(_roomy ? 44 : 34) }); grid.ColumnDefinitions.Add(new()); grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(_roomy ? 72 : 58) });
        return grid;
    }
    private TextBlock Cell(Grid grid, int row, int column, double size, string resource)
    {
        var cell = Label("", size, resource); cell.HorizontalAlignment = column == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        SetRow(cell, row); SetColumn(cell, column); grid.Children.Add(cell); return cell;
    }
    private FrameworkElement LapTable(bool large = false, int rows = 0)
    {
        rows = rows > 0 ? rows : _layout.LapRows;
        double rowHeight = large ? 32 : 22, small = large ? 14 : 10, number = large ? 14 : 11, figure = large ? 18 : 12;
        var table = new Grid { VerticalAlignment = VerticalAlignment.Top };
        table.RowDefinitions.Add(new() { Height = GridLength.Auto }); table.RowDefinitions.Add(new());
        if (_layout.LapHeader || large)
        {
            var titles = LapGrid(); titles.Height = large ? 30 : 20;
            Cell(titles, 0, 0, small, "PanelTertiary").Text = "#";
            Cell(titles, 0, 1, small, "PanelTertiary").Text = Loc.T("分段", "Split");
            Cell(titles, 0, 2, small, "PanelTertiary").Text = Loc.T("累计", "Total");
            var rule = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = titles };
            rule.SetResourceReference(Border.BorderBrushProperty, "PanelTrack"); table.Children.Add(rule);
        }
        var records = _lapRecords = LapGrid(); SetRow(records, 1);
        for (int at = 0; at < rows; at++)
        {
            records.RowDefinitions.Add(new() { Height = new GridLength(rowHeight) });
            _lapLabels.Add(new(Cell(records, at, 0, number, "PanelTertiary"), Cell(records, at, 1, figure, "PanelPrimary"),
                Cell(records, at, 2, figure, "PanelSecondary"), Cell(records, at, 3, small, "PanelTertiary")));
        }
        table.Children.Add(records);
        return table;
    }

    private void RefreshLaps()
    {
        if (_lapRecords is null) return;
        var timer = _workspace.Timer; var options = timer.Options; var laps = timer.Laps;
        int pages = MiniAppsLayout.PageCount(laps.Count, _lapLabels.Count);
        _lapPage = Math.Clamp(_lapPage, 0, pages - 1);
        if (_lapButton is not null) _lapButton.IsEnabled = timer.CanLap;
        string key = $"{laps.Count}/{_lapPage}/{options.StopwatchHundredths}/{PanelTheme.Generation}";
        if (_lapKey == key) return;
        bool animate = _lapKey.Length > 0; _lapKey = key;
        if (_lapPageLabel is not null)
        {
            _lapPageLabel.Text = $"{_lapPage + 1}/{pages}";
            _lapPageLabel.ToolTip = Loc.T($"共 {laps.Count} 条，最多 {options.StopwatchLapLimit} 条", $"{laps.Count} laps, limit {options.StopwatchLapLimit}");
        }
        if (_lapPrevious is not null) _lapPrevious.IsEnabled = _lapPage > 0;
        if (_lapNext is not null) _lapNext.IsEnabled = _lapPage < pages - 1;
        string Format(double seconds) => options.StopwatchHundredths ? TimerVisuals.LapTime(seconds) : TimerSession.Format(seconds);
        // Fastest and slowest splits, once there are enough laps for the comparison to mean something.
        int fastest = -1, slowest = -1;
        if (laps.Count >= 3)
        {
            fastest = slowest = 0;
            for (int i = 1; i < laps.Count; i++)
            {
                if (laps[i].SplitSeconds < laps[fastest].SplitSeconds) fastest = i;
                if (laps[i].SplitSeconds > laps[slowest].SplitSeconds) slowest = i;
            }
            if (laps[slowest].SplitSeconds <= laps[fastest].SplitSeconds) slowest = -1;
        }
        var shown = laps.Reverse().Skip(_lapPage * _lapLabels.Count).Take(_lapLabels.Count).ToArray();
        for (int at = 0; at < _lapLabels.Count; at++)
        {
            var row = _lapLabels[at];
            if (at < shown.Length)
            {
                var item = shown[at]; int index = item.Number - 1;
                row.Number.Text = $"{item.Number:00}"; row.Split.Text = Format(item.SplitSeconds); row.Total.Text = Format(item.ElapsedSeconds);
                bool best = index == fastest, slow = index == slowest;
                row.Mark.Text = best ? Loc.T("最快", "Fastest") : slow ? Loc.T("最慢", "Slowest") : "";
                if (best || slow) { var brush = UI.Brush(best ? TimerVisuals.Faster : TimerVisuals.Slower); row.Mark.Foreground = brush; row.Split.Foreground = brush; }
                else { row.Mark.SetResourceReference(TextBlock.ForegroundProperty, "PanelTertiary"); row.Split.SetResourceReference(TextBlock.ForegroundProperty, "PanelPrimary"); }
                string description = Loc.T($"第 {item.Number} 段，分段 {Format(item.SplitSeconds)}，累计 {Format(item.ElapsedSeconds)}", $"Lap {item.Number}, split {Format(item.SplitSeconds)}, total {Format(item.ElapsedSeconds)}")
                    + (row.Mark.Text.Length > 0 ? ", " + row.Mark.Text : "");
                SetColumnSpan(row.Number, 1); row.Number.ToolTip = row.Split.ToolTip = row.Total.ToolTip = description; AutomationProperties.SetName(row.Number, description);
            }
            else
            {
                // The empty-state message spans the row; it is not a lap number.
                row.Number.Text = at == 0 ? options.StopwatchLaps ? Loc.T("尚无分段 · 点 + 计次", "No laps yet · press + to record one") : Loc.T("分段记录已关闭", "Lap recording off") : "";
                row.Split.Text = row.Total.Text = row.Mark.Text = ""; SetColumnSpan(row.Number, 4);
                AutomationProperties.SetName(row.Number, row.Number.Text); row.Number.ToolTip = row.Number.Text; row.Split.ToolTip = row.Total.ToolTip = null;
            }
        }
        if (_delta is { Child: TextBlock deltaText })
        {
            if (laps.Count >= 2)
            {
                double change = laps[^1].SplitSeconds - laps[^2].SplitSeconds, size = Math.Abs(change);
                string accent = change <= 0 ? TimerVisuals.Faster : TimerVisuals.Slower;
                deltaText.Text = (change <= 0 ? "−" : "+") + (size < 60 ? size.ToString("0.00", CultureInfo.CurrentCulture) + " s" : TimerSession.Format(size));
                deltaText.Foreground = UI.Brush(accent); _delta.Background = UI.Brush(TimerVisuals.Tint(accent, 0x26)); _delta.Visibility = Visibility.Visible;
                string words = change <= 0 ? Loc.T("比上一段快", "faster than the previous lap") : Loc.T("比上一段慢", "slower than the previous lap");
                _delta.ToolTip = deltaText.Text + " " + words; AutomationProperties.SetName(_delta, (string)_delta.ToolTip);
            }
            else _delta.Visibility = Visibility.Collapsed;
        }
        // Keep buttons and the running clock in place; only the changed record area brightens.
        if (animate && IsVisible) PageHandover.Brighten(_lapRecords);
    }

    private FieldSpec LapLimitSpec()
    {
        var o = _workspace.Options;
        return new("laplimit", Loc.T("记录上限", "Lap limit"), o.StopwatchLapLimit, 1, 200, value => _workspace.Options.StopwatchLapLimit = value, Loc.T("记录上限", "Lap limit"), Loc.T("段", "laps"));
    }
    private FieldSpec[] PomodoroSpecs()
    {
        var o = _workspace.Options; string min = Loc.T("分", "min");
        return [new("focus", Loc.T("专注时长", "Focus length"), o.FocusMinutes, 1, 180, value => _workspace.Options.FocusMinutes = value, Loc.T("专注", "Focus"), min),
            new("short", Loc.T("短休息", "Short break"), o.ShortBreakMinutes, 1, 60, value => _workspace.Options.ShortBreakMinutes = value, Loc.T("短休息", "Short break"), min),
            new("long", Loc.T("长休息", "Long break"), o.LongBreakMinutes, 1, 120, value => _workspace.Options.LongBreakMinutes = value, Loc.T("长休息", "Long break"), min),
            new("rounds", Loc.T("长休息间隔", "Sessions per long break"), o.Rounds, 1, 12, value => _workspace.Options.Rounds = value, Loc.T("长休息间隔", "Long after"), Loc.T("轮", "sessions"))];
    }

    // One deliberate editing view: the value, its unit and Done, in place of the card.
    private FrameworkElement Editor()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        double height = Math.Min(80, _layout.DetailHeight);
        if (_countdownEdit) row.Children.Add(CountdownInputs(height));
        else if (_fieldEdit is { } spec)
        {
            var input = Input(spec); input.Fit(Math.Round(height * 2.5), height); row.Children.Add(input);
            var unit = Label(spec.Unit, height >= 56 ? 22 : 12, "PanelTertiary"); unit.Margin = new Thickness(12, 0, 28, 0); row.Children.Add(unit);
        }
        var done = TimerVisuals.RoundButton(_owner, "M 6,12.5 L 10.5,17 L 18,7.5", Loc.T("完成", "Done"), FinishEdit, Math.Min(72, height), TimerVisuals.ThemeAccent);
        done.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(done);
        // The fields grow with their digits; on a narrow card the whole row scales down instead of running past the edges.
        return new Viewbox { Child = row, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(16, 0, 16, 0) };
    }
    private FrameworkElement CountdownInputs(double height)
    {
        var options = _workspace.Options;
        var fields = new StackPanel { Orientation = Orientation.Horizontal };
        // As wide as the page allows: three steppers, their unit words and the Done button share the width.
        double width = Math.Clamp((_layout.Width - 2 * _layout.Pad - 130) / 3 - 56, 80, 230);
        foreach (var (label, unit, value, max) in new[] { (Loc.T("小时", "Hours"), Loc.T("时", "h"), options.CountdownSeconds / 3600, 99),
            (Loc.T("分钟", "Minutes"), Loc.T("分", "min"), options.CountdownSeconds / 60 % 60, 59), (Loc.T("秒", "Seconds"), Loc.T("秒", "sec"), options.CountdownSeconds % 60, 59) })
        {
            var input = new RollingStepper(_owner, label, value, 0, max) { Tag = "duration-" + _inputs.Count }; input.Fit(width, height);
            fields.Children.Add(input); _inputs.Add(input);
            var suffix = Label(unit, height >= 56 ? 22 : 11, "PanelTertiary"); suffix.Margin = new Thickness(10, 0, height >= 56 ? 22 : 14, 0); suffix.ToolTip = label; fields.Children.Add(suffix);
            input.ValueChanged += _ =>
            {
                if (_inputs.Count != 3) return;
                int total = _inputs[0].Value * 3600 + _inputs[1].Value * 60 + _inputs[2].Value;
                if (total == 0) { _inputs[2].SetValue(1, false); total = 1; }
                _workspace.Options.CountdownSeconds = total; SavePreferences();
            };
        }
        return fields;
    }
    private void FinishEdit()
    {
        foreach (var input in _inputs) if (!input.CommitEdit()) { input.BeginEdit(); return; }
        _fieldEdit = null; _countdownEdit = false; Update();
    }
    private RollingStepper Input(FieldSpec spec)
    {
        var input = new RollingStepper(_owner, spec.Label, spec.Value, spec.Min, spec.Max) { Tag = spec.Id };
        input.ValueChanged += value =>
        {
            spec.Set(value);
            if (_fieldEdit?.Id == spec.Id) _fieldEdit = _fieldEdit with { Value = value };
            SavePreferences();
        };
        _inputs.Add(input); return input;
    }
    private void SavePreferences()
    {
        _renderedOptions = _workspace.Options.Copy();
        _workspace.SaveOptions(); Update();
    }
    private static bool SamePreferences(TimerOptions options, TimerOptions? rendered) => rendered is not null &&
        options.Enabled == rendered.Enabled && options.PomodoroEnabled == rendered.PomodoroEnabled && options.CountdownEnabled == rendered.CountdownEnabled &&
        options.StopwatchEnabled == rendered.StopwatchEnabled && options.Mode == rendered.Mode && options.DefaultMode == rendered.DefaultMode &&
        options.Widgets.SequenceEqual(rendered.Widgets) &&
        options.FocusMinutes == rendered.FocusMinutes && options.ShortBreakMinutes == rendered.ShortBreakMinutes && options.LongBreakMinutes == rendered.LongBreakMinutes &&
        options.Rounds == rendered.Rounds && options.CountdownSeconds == rendered.CountdownSeconds && options.StopwatchLaps == rendered.StopwatchLaps &&
        options.StopwatchLapLimit == rendered.StopwatchLapLimit && options.StopwatchHundredths == rendered.StopwatchHundredths;
    private void Start()
    {
        foreach (var input in _inputs) if (!input.CommitEdit()) { input.BeginEdit(); return; }
        var options = _workspace.Options; options.Normalize();
        if (_workspace.Timer.Start(options.Mode, options)) _showControls();
    }
    private Button Action(string label, Action action, string? glyph = null)
    {
        var button = TimerVisuals.Button(_owner, glyph ?? label, action, label);
        button.Height = 30; button.Padding = new Thickness(glyph is null ? 9 : 7, 0, glyph is null ? 9 : 7, 0);
        button.Background = Brushes.Transparent;
        return button;
    }
    private static TextBlock Label(string text, double size, string resource = "PanelSecondary")
    {
        var label = TimerVisuals.Text(text, size, resource); label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.ToolTip = text; return label;
    }
}
