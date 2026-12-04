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
    private TextBlock? _speedFigure, _speedUnit;
    private int _speedLength, _speedBuiltLength;
    private long _speedShrinkSince;
    private FrameworkElement? _compactSpeed;
    private bool _speedHooked, _speedHidden, _speedFaded;
    private long _speedDemoStart;
    private int _speedDemoStep;
    private long _speedActiveMs = Environment.TickCount64, _speedRequests, _speedOutput;

    private FrameworkElement? CompactAgentSpeed(double scale, bool vertical = false)
    {
        _compactSpeed = null;
        if (!Settings.ShowsAgentSpeed(EffectiveStyle)) { _speedTimer.Stop(); _speedOrb = null; return null; }
        _app.EnsureSpeedWatcher();
        if (!_speedHooked) { _speedTimer.Tick += (_, _) => TickSpeed(); _speedHooked = true; }
        if (!_speedTimer.IsEnabled) _speedTimer.Start();
        if (_speedHidden) return null;

        // The orb is as large as the quota and monitor rings; its aura, waves and rays spill past it. Beside it the figure and its unit, in the
        // type of the system readings and the weather (CompactScreenTime): the figure is as wide as its digits, so nothing moves
        // while it counts, and the row is built again when it gains or loses a digit (UpdateSpeed).
        // The orb is one element kept across the row's rebuilds, so its motion and effects go on instead of starting again from 0.
        var side = CompactMusicLayout.StatusRingSize(Settings.QuotaRingStyle, scale);
        var created = _speedOrb is null;
        _speedOrb ??= new SpeedOrb { VerticalAlignment = VerticalAlignment.Center };
        (_speedOrb.Parent as Panel)?.Children.Remove(_speedOrb);
        _speedOrb.Side = side; _speedOrb.OrbStyle = Settings.SpeedStyle; _speedOrb.Intensity = Settings.SpeedIntensity; _speedOrb.Animate = Settings.Animations;
        _speedOrb.HorizontalAlignment = HorizontalAlignment.Left;
        double textSize = CompactMusicLayout.CollapsedTextSize(Settings.QuotaRingStyle, scale, CompactFigureSize);
        var face = Fonts.Face(UiFontRole.Panel);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        _speedFigure = WeatherText("", textSize); _speedUnit = WeatherText("", textSize);
        foreach (var text in new[] { _speedFigure, _speedUnit }) { text.FontFamily = face.FontFamily; text.FontWeight = FontWeights.Normal; }
        _speedUnit.Foreground = UI.Brush(Look.Secondary);
        _speedUnit.FontSize = textSize * 0.56;
        _speedFigure.TextAlignment = TextAlignment.Right;
        _speedFigure.Margin = vertical ? new Thickness(0, 2 * scale, 0, 0) : new Thickness(5 * scale, 0, 0, 0);
        // The figure stands level with the middle of the ring, as the readings of the system monitor do; its unit, small, follows it
        // on the same baseline.
        _speedFigure.TextAlignment = TextAlignment.Right; _speedFigure.Margin = new Thickness(0);
        _speedFigure.VerticalAlignment = _speedUnit.VerticalAlignment = vertical ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        _speedUnit.Margin = vertical ? new Thickness(0) : new Thickness(2 * scale, 0, 0, Descent(face, textSize) - Descent(face, _speedUnit.FontSize));
        var reading = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _speedFigure, _speedUnit } };
        reading.Margin = vertical ? new Thickness(0, 2 * scale, 0, 0) : new Thickness(5 * scale, 0, 0, 0);
        if (vertical) _speedFigure.HorizontalAlignment = _speedUnit.HorizontalAlignment = HorizontalAlignment.Center;
        var content = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Children = { _speedOrb, reading } };
        if (vertical) { _speedOrb.HorizontalAlignment = HorizontalAlignment.Center; reading.Height = double.NaN; }
        // UpdateSpeed asks for a new row when the figure grows past the one built; while building there is none to compare.
        _speedBuiltLength = 0;
        UpdateSpeed(Demo() ?? Speed());
        if (created) _speedOrb.Snap();
        _speedBuiltLength = _speedLength; _speedShrinkSince = 0;
        // Fixed to the width of the digits it shows (every digit as wide as an 8), so counting never moves the row.
        var sample = new TextBlock { FontFamily = face.FontFamily, FontWeight = FontWeights.Normal, FontSize = textSize, Text = System.Text.RegularExpressions.Regex.Replace(_speedFigure.Text, @"\d", "8") };
        sample.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _speedFigure.Width = Math.Ceiling(sample.DesiredSize.Width);
        if (!vertical) { CenterDigits(_speedFigure, dpi); _speedUnit.RenderTransform = _speedFigure.RenderTransform; }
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

    // The room under the baseline of a text in this face, to put two sizes on one baseline.
    private double Descent(Typeface face, double size)
    {
        var formatted = new FormattedText("0", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(face.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        return formatted.Height - formatted.Baseline;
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
        if (_speedOrb is null || _speedFigure is null || _speedUnit is null) return;
        var redline = Settings.SpeedRedline;
        var now = Environment.TickCount64;
        var tier = _speedTiers.Update(snapshot.Live, redline, now);
        _speedOrb.Set(snapshot.Live, redline, tier);
        if (Settings.SpeedPulses && snapshot.Today.Requests > _speedRequests && _speedRequests > 0)
            _speedOrb.Pulse(Math.Log10(Math.Max(1, snapshot.Today.Output - _speedOutput)) / 4);
        _speedRequests = snapshot.Today.Requests; _speedOutput = snapshot.Today.Output;
        if (Settings.SpeedCelebratePeaks && _speedPeaks.Update(snapshot.Live, now)) _speedOrb.Peak();
        string value, unit;
        if (Settings.SpeedUnit == SpeedUnit.Cost)
        {
            var (amount, symbol) = _app.SpeedMoney(snapshot.CostPerSecondUsd, Shared.ConverterBaseCurrency);
            value = (snapshot.CostKnownShare < 0.995 && amount > 0 ? "≥" : "") + SpeedFormat.Money(amount);
            unit = symbol + "/s";
        }
        else { value = SpeedFormat.Tokens(snapshot.Live); unit = "tok/s"; }
        _speedFigure!.Text = value; _speedUnit!.Text = unit;
        _speedLength = value.Length;
        // The row is built again when the figure gains a character at once, and when it has stayed shorter for 5 s (so a speed
        // hovering at 99 and 100 does not rebuild it each time).
        if (_speedBuiltLength == 0 || _inRenderCompact) return;
        if (_speedLength > _speedBuiltLength) { RenderCompact(); return; }
        if (_speedLength == _speedBuiltLength) { _speedShrinkSince = 0; return; }
        if (_speedShrinkSince == 0) _speedShrinkSince = now;
        else if (now - _speedShrinkSince >= 5000) RenderCompact();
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
