// Ported from BrimDeck (MoFeng2223/BrimDeck), renamed for DeckIsland.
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

// Shared language for the configuration page, the activity strip and its compact presentation.
internal static class TimerVisuals
{
    internal static string ModeName(TimerMode mode) => mode switch
    { TimerMode.Pomodoro => Loc.T("番茄钟", "Pomodoro"), TimerMode.Countdown => Loc.T("倒计时", "Countdown"), _ => Loc.T("秒表", "Stopwatch") };
    internal static string PhaseName(TimerSession timer) => timer.Status switch
    {
        TimerStatus.Waiting => Loc.T("下一轮专注", "Next focus"),
        TimerStatus.Completed => Loc.T("计时完成", "Time's up"),
        _ => timer.Phase switch
        { TimerPhase.Focus => Loc.T("专注", "Focus"), TimerPhase.ShortBreak => Loc.T("短休息", "Short break"), TimerPhase.LongBreak => Loc.T("长休息", "Long break"), TimerPhase.Countdown => Loc.T("倒计时", "Countdown"), _ => Loc.T("秒表", "Stopwatch") }
    };
    internal static string LapTime(double seconds) => TimerSession.Format(seconds) + $".{(long)(seconds * 100) % 100:00}";
    internal static string Time(TimerSession timer) => timer.Mode == TimerMode.Stopwatch
        ? TimerSession.Format(timer.ElapsedSeconds) : TimerSession.Format(timer.RemainingSeconds, true);
    // Every phase uses the selected theme's accent; the phase is always named in text, so colour is never the only signal.
    internal static string Accent(TimerSession timer) => ThemeAccent;
    internal static string ThemeAccent => Application.Current?.TryFindResource("PanelAccent") is SolidColorBrush brush
        ? $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}" : "#0A84FF";
    // Lap comparison colours; each is paired with a word, never used alone.
    internal static string Faster => PanelTheme.Dark ? "#3DD68C" : "#1A7F4B";
    internal static string Slower => PanelTheme.Dark ? "#FF7A6B" : "#C2362B";
    internal static TextBlock Text(string text, double size = 13, string resource = "PanelPrimary")
    {
        var block = UI.Centered(text, size, UI.Primary);
        block.SetResourceReference(TextBlock.ForegroundProperty, resource); return block;
    }
    internal static Button Button(FrameworkElement owner, string label, Action action, string? tip = null)
    {
        var button = new Button { Content = label, Height = 32, Padding = new Thickness(12, 0, 12, 0), FontFamily = UI.PanelFont, FontSize = 12 };
        if (owner.TryFindResource("PanelTextButton") is Style style) button.Style = style;
        button.SetResourceReference(Control.ForegroundProperty, "PanelPrimary");
        button.Click += (_, e) => { e.Handled = true; action(); };
        AutomationProperties.SetName(button, tip ?? label);
        if (tip is not null) button.ToolTip = tip;
        return button;
    }
    internal static FrameworkElement Icon(string color, double size = 18)
    {
        var path = new Path { Data = Geometry.Parse(TimerModule.IconPath),
            Stroke = UI.Brush(color), StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }
    internal static FrameworkElement Playback(bool running, string color)
    {
        var path = new Path { Fill = UI.Brush(color), Data = Geometry.Parse(running ? "M 6,4 H 10 V 20 H 6 Z M 14,4 H 18 V 20 H 14 Z" : "M 7,4 L 21,12 L 7,20 Z") };
        return new Viewbox { Width = 18, Height = 18, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }

    // Glyphs on a 24-unit grid; filled ones are solids, the rest are 2-unit round strokes.
    internal const string PlayGlyph = "M 8,5 L 19,12 L 8,19 Z", PauseGlyph = "M 7,5 H 10.5 V 19 H 7 Z M 13.5,5 H 17 V 19 H 13.5 Z",
        StopGlyph = "M 7,7 H 17 V 17 H 7 Z", ExpandGlyph = "M 10,6 H 18 V 14 M 18,6 L 7,17", LapGlyph = "M 12,6 V 18 M 6,12 H 18",
        ResetGlyph = "M 6.5,9 A 7,7 0 1 1 5.5,13.5 M 6,4.5 V 9 H 10.5", NextGlyph = "M 6,5 L 15,12 L 6,19 Z M 16,5 H 19 V 19 H 16 Z";
    internal static FrameworkElement Glyph(string data, string? color, double size)
    {
        bool filled = data.EndsWith('Z');
        var path = new Path { Data = Geometry.Parse(data), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        var property = filled ? Shape.FillProperty : Shape.StrokeProperty;
        if (!filled) path.StrokeThickness = 2.2;
        if (color is null) path.SetResourceReference(property, "PanelPrimary"); else path.SetValue(property, UI.Brush(color));
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }
    // A quiet fill of the phase colour (accent strings are #RRGGBB).
    internal static string Tint(string accent, int alpha = 0x2E) => $"#{alpha:X2}{accent.TrimStart('#')}";
    // Focus sessions finished in the current cycle; a break counts the session it follows.
    internal static int CycleDone(TimerSession timer) => timer.Phase == TimerPhase.Focus && timer.Status != TimerStatus.Waiting
        ? timer.CompletedFocus % timer.Rounds : (Math.Max(1, timer.CompletedFocus) - 1) % timer.Rounds + 1;
    internal static string SessionOf(TimerSession timer)
    {
        int at = Math.Min(timer.Rounds, CycleDone(timer) + (timer.Phase == TimerPhase.Focus && timer.Status != TimerStatus.Waiting ? 1 : 0));
        return Loc.T($"第 {at}/{timer.Rounds} 轮", $"{at} of {timer.Rounds}");
    }
    // Countdown and Pomodoro drain from full as time runs out; the stopwatch sweeps once a minute.
    internal static double RingFraction(TimerSession timer) => !timer.Active || timer.Status == TimerStatus.Completed ? 1
        : timer.Mode == TimerMode.Stopwatch ? timer.ElapsedSeconds % 60 / 60 : 1 - timer.Progress;
    // Phase pill: accent text on its own tint, with a dot that breathes while the timer runs.
    internal static Border Chip(string text, string accent, bool breathing, double size = 11)
    {
        var dot = new Ellipse { Width = 6, Height = 6, Fill = UI.Brush(accent), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        if (breathing && Soft.Enabled)
            dot.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, .3, TimeSpan.FromSeconds(1))
            { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
              EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut } });
        var label = new TextBlock { Text = text, FontFamily = UI.PanelFont, FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = UI.Brush(accent), VerticalAlignment = VerticalAlignment.Center };
        var chip = new Border { CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 3, 10, 3), Background = UI.Brush(Tint(accent, 0x24)),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, label } } };
        AutomationProperties.SetName(chip, text); return chip;
    }
    // Round control: the primary one carries the phase tint, secondary ones sit on the panel fill.
    internal static ModuleControlButton RoundButton(FrameworkElement owner, string glyph, string label, Action action, double size, string? accent = null)
    {
        var face = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
            Child = Glyph(glyph, accent, Math.Round(size * (accent is null ? .42 : .46))) };
        if (accent is not null) face.Background = UI.Brush(Tint(accent, 0x33)); else face.SetResourceReference(Border.BackgroundProperty, "PanelFillSelected");
        var button = new ModuleControlButton { Width = size, Height = size, Padding = new Thickness(0), AnimationsEnabled = Soft.Enabled, Content = face, ToolTip = label };
        if (owner.TryFindResource("ModuleControl") is Style style) button.Style = style;
        ToolTipService.SetIsEnabled(button, true); AutomationProperties.SetName(button, label);
        button.Click += (_, e) => { e.Handled = true; action(); };
        return button;
    }
}

