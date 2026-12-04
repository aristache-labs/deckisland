using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// The collapsed row's speed orb: the orb and the live figure beside it. A timer updates them in place, so the row is built
// again only when the part appears or leaves (Hide when idle).
public partial class MainWindow
{
    private const double SpeedIdleSeconds = 60, SpeedFadedOpacity = 0.45;
    private readonly DispatcherTimer _speedTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly SpeedTierTracker _speedTiers = new();
    private readonly SpeedPeakDetector _speedPeaks = new();
    private SpeedOrb? _speedOrb;
    private TextBlock? _speedFigure;
    private FrameworkElement? _compactSpeed;
    private bool _speedHooked, _speedHidden, _speedFaded;
    private long _speedDemoStart;
    private int _speedDemoStep;
    private long _speedActiveMs = Environment.TickCount64, _speedRequests, _speedOutput;

    private FrameworkElement? CompactAgentSpeed(double scale, bool vertical = false)
    {
        _compactSpeed = null; _speedOrb = null;
        if (!Settings.ShowsAgentSpeed(EffectiveStyle)) { _speedTimer.Stop(); return null; }
        _app.EnsureSpeedWatcher();
        if (!_speedHooked) { _speedTimer.Tick += (_, _) => TickSpeed(); _speedHooked = true; }
        if (!_speedTimer.IsEnabled) _speedTimer.Start();
        if (_speedHidden) return null;

        var size = CompactMusicLayout.CollapsedTextSize(Settings.QuotaRingStyle, scale, 12.5) * 0.9;
        var face = Fonts.Face(UiFontRole.Panel);
        // The ring takes the bar's whole height, so its style and effects can be seen; the unit sits inside it.
        var side = Math.Round(30 * scale);
        _speedOrb = new SpeedOrb { Side = side, OrbStyle = Settings.SpeedStyle, Intensity = Settings.SpeedIntensity, Animate = Settings.Animations, VerticalAlignment = VerticalAlignment.Center };
        _speedFigure = new TextBlock { FontFamily = face.FontFamily, FontWeight = FontWeights.SemiBold, FontSize = size, Foreground = UI.Brush(Look.Primary), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
        // A fixed width for the figure, so a changing number never moves the row.
        var sample = new TextBlock { FontFamily = face.FontFamily, FontWeight = FontWeights.SemiBold, FontSize = size, Text = Settings.SpeedUnit == SpeedUnit.Cost ? "≥.0000" : "888" };
        sample.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _speedFigure.Width = Math.Ceiling(sample.DesiredSize.Width) + 2;
        _speedFigure.TextAlignment = vertical ? TextAlignment.Center : TextAlignment.Right;
        var content = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Children = { _speedFigure, _speedOrb } };
        _speedFigure.Margin = vertical ? new Thickness(0, 0, 0, 2 * scale) : new Thickness(0, 0, 4 * scale, 0);
        if (vertical) _speedOrb.HorizontalAlignment = _speedFigure.HorizontalAlignment = HorizontalAlignment.Center;
        UpdateSpeed(Speed());
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        content.Width = Math.Ceiling(content.DesiredSize.Width + 2 * scale);
        content.Height = Math.Ceiling(Math.Max(content.DesiredSize.Height, side));
        content.Opacity = _speedFaded ? SpeedFadedOpacity : 1;
        AutomationProperties.SetName(content, Loc.T("智能体速度", "Agent speed"));
        _compactSpeed = content;
        return content;
    }

    // Preview Effects: a 20 s sweep through every tier, on the orb of the collapsed row.
    internal void StartSpeedDemo()
    {
        _speedDemoStart = Environment.TickCount64; _speedDemoStep = 0; _speedHidden = false;
        if (Settings.ShowsAgentSpeed(EffectiveStyle)) RenderCompact();
    }

    private SpeedSnapshot? Demo()
    {
        if (_speedDemoStart == 0) return null;
        var seconds = (Environment.TickCount64 - _speedDemoStart) / 1000.0;
        if (seconds > SpeedDemo.Seconds) { _speedDemoStart = 0; return null; }
        var step = (int)(seconds / 1.5);
        if (step != _speedDemoStep && Settings.SpeedPulses && seconds > 1) _speedOrb?.Pulse(0.7);
        if (_speedDemoStep < 8 && step >= 8 && Settings.SpeedCelebratePeaks) _speedOrb?.Peak();
        _speedDemoStep = step;
        return SpeedSnapshot.Demo(SpeedDemo.Value(seconds, Settings.SpeedRedline));
    }

    private SpeedSnapshot Speed()
    {
        Func<string, bool>? filter = Settings.SpeedSource is "all" or "" ? null : source => source == Settings.SpeedSource;
        return _app.Speed.Snapshot(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds(), filter);
    }

    private void TickSpeed()
    {
        if (!Settings.ShowsAgentSpeed(EffectiveStyle)) { _speedTimer.Stop(); return; }
        var snapshot = Demo() ?? Speed();
        var now = Environment.TickCount64;
        var active = snapshot.Live >= SpeedHeat.CruiseThreshold || snapshot.Generating > 0;
        if (active) _speedActiveMs = now;
        var idle = (now - _speedActiveMs) / 1000.0 >= SpeedIdleSeconds;

        if (Settings.SpeedIdle == SpeedIdle.Hide && idle != _speedHidden && (idle || active))
        {
            _speedHidden = idle;
            RenderCompact();
            return;
        }
        if (_speedHidden && active) { _speedHidden = false; RenderCompact(); return; }
        var faded = Settings.SpeedIdle == SpeedIdle.Fade && idle;
        if (faded != _speedFaded)
        {
            _speedFaded = faded;
            if (_compactSpeed is not null)
            {
                if (Settings.Animations) _compactSpeed.BeginAnimation(OpacityProperty, new DoubleAnimation(faded ? SpeedFadedOpacity : 1, TimeSpan.FromMilliseconds(600)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
                else _compactSpeed.Opacity = faded ? SpeedFadedOpacity : 1;
            }
        }
        UpdateSpeed(snapshot);
    }

    private void UpdateSpeed(SpeedSnapshot snapshot)
    {
        if (_speedOrb is null || _speedFigure is null) return;
        var redline = Settings.SpeedRedline;
        var now = Environment.TickCount64;
        var tier = _speedTiers.Update(snapshot.Live, redline, now);
        _speedOrb.Set(snapshot.Live, redline, tier);
        if (Settings.SpeedPulses && snapshot.Today.Requests > _speedRequests && _speedRequests > 0)
            _speedOrb.Pulse(Math.Log10(Math.Max(1, snapshot.Today.Output - _speedOutput)) / 4);
        _speedRequests = snapshot.Today.Requests; _speedOutput = snapshot.Today.Output;
        if (Settings.SpeedCelebratePeaks && _speedPeaks.Update(snapshot.Live, now)) _speedOrb.Peak();
        if (Settings.SpeedUnit == SpeedUnit.Cost)
        {
            var (amount, symbol) = _app.SpeedMoney(snapshot.CostPerSecondUsd, Shared.ConverterBaseCurrency);
            _speedFigure.Text = (snapshot.CostKnownShare < 0.995 && amount > 0 ? "≥" : "") + SpeedFormat.Money(amount);
            _speedOrb.Unit = symbol + "/s";
        }
        else { _speedFigure.Text = SpeedFormat.Tokens(snapshot.Live); _speedOrb.Unit = "tok/s"; }
    }
}

internal static class SpeedFormat
{
    private static readonly System.Globalization.CultureInfo Culture = System.Globalization.CultureInfo.InvariantCulture;

    // 999, then 1k, 1.1k, 1.2k … 9.9k, 12k … 999k, 1M, 1.1M: short enough for the collapsed bar. Truncated, so a figure never jumps up.
    public static string Tokens(double value)
    {
        if (value < 999.5) return Math.Round(value).ToString("0", Culture);
        var (scaled, suffix) = value >= 999_500 ? (value / 1_000_000, "M") : (value / 1000, "k");
        var shown = scaled < 10 ? Math.Floor(scaled * 10) / 10 : Math.Floor(scaled);
        return shown.ToString(scaled < 10 ? "0.#" : "0", Culture) + suffix;
    }

    // The tiny per-second amounts of a price, without the leading zero: .0037, then 1.23, 12.3, 123.
    public static string Money(decimal amount) => amount switch
    {
        >= 100m => amount.ToString("0", Culture),
        >= 10m => amount.ToString("0.0", Culture),
        >= 1m => amount.ToString("0.00", Culture),
        _ => amount.ToString("0.0000", Culture).TrimStart('0')
    };
}
