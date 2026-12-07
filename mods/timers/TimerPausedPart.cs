using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Loc = DeckIsland.ModuleLocalization;
using UI = DeckIsland.ModuleUi;

namespace DeckIsland.Timers;

// A paused timer does not take the collapsed row; it sits beside the row's other readings as a small chip:
// the pause icon in its ring and the word Focus or Break (the mode's name for a countdown or stopwatch).
internal sealed class TimerPausedPart(TimerWorkspace workspace) : IModuleCompactPart
{
    public IModuleView CreateView(ModuleViewContext context) => new TimerPausedView(workspace);
    public string? Title => "暂停的计时器";
    public string? TitleEn => "Paused timer";
}

internal sealed class TimerPausedView : Grid, IModuleView, IModuleLayoutView, IModuleCompactWidth
{
    private readonly TimerWorkspace _workspace;
    private TimerRing? _ring;
    private Path? _bars;
    private TextBlock? _label;
    private double _scale = -1;
    public FrameworkElement Element => this;

    internal TimerPausedView(TimerWorkspace workspace)
    {
        _workspace = workspace; workspace.Changed += Refresh; Build(1);
    }

    private static string Phrase(TimerSession timer) => timer.Mode != TimerMode.Pomodoro ? TimerVisuals.ModeName(timer.Mode)
        : timer.Phase == TimerPhase.Focus ? Loc.T("专注", "Focus") : Loc.T("休息", "Break");
    private bool Paused => _workspace.Timer.Status == TimerStatus.Paused;
    public bool Present => Paused;
    // Room for the ring, a gap and the word; Chinese characters are about twice as wide as Latin ones.
    public double? PreferredWidth => Paused ? 19 + 7 + Phrase(_workspace.Timer).Sum(c => c > 255 ? 12.5 : 6.8) : null;
    public double? CompactWidth => null;

    private void Build(double scale)
    {
        Children.Clear(); _scale = scale; ColumnDefinitions.Clear();
        ColumnDefinitions.Add(new() { Width = GridLength.Auto }); ColumnDefinitions.Add(new());
        _bars = new Path { Data = Geometry.Parse("M 6,4 H 10 V 20 H 6 Z M 14,4 H 18 V 20 H 14 Z") };
        var icon = new Viewbox { Width = 9 * scale, Height = 9 * scale, Child = new Canvas { Width = 24, Height = 24, Children = { _bars } } };
        _ring = new TimerRing(19 * scale, Math.Max(1.5, 2.4 * scale), icon) { VerticalAlignment = VerticalAlignment.Center };
        _label = new TextBlock { FontFamily = UI.PanelFont, FontSize = 11 * scale, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(7 * scale, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        SetColumn(_label, 1); Children.Add(_ring); Children.Add(_label); Refresh();
    }

    public void SetViewport(double width, double height, double scale = 1)
    {
        scale = Math.Clamp(scale, .75, 2);
        if (Math.Abs(scale - _scale) > .01) Build(scale);
    }
    public void SetViewport(ModuleViewport viewport) => SetViewport(viewport.Width, viewport.Height, viewport.ContentScale);

    public void Refresh()
    {
        var timer = _workspace.Timer; string color = TimerVisuals.Accent(timer);
        if (_ring is null || _bars is null || _label is null) return;
        _bars.Fill = UI.Brush(color); _label.Foreground = UI.Brush(color); _label.Text = Phrase(timer);
        _ring.Set(TimerVisuals.RingFraction(timer), color, false);
    }

    public void Dispose() { _workspace.Changed -= Refresh; Children.Clear(); }
}
