using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// The collapsed row's speed orbs: each an orb with the live figure beside it, counting its own sources. A timer updates them in
// place, so the row is built again only when a part appears or leaves (Hide when idle) or a figure gains a character.
public partial class MainWindow
{
    private const double SpeedIdleSeconds = 60, SpeedFadedOpacity = 0.45;
    private readonly DispatcherTimer _speedTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Dictionary<string, SpeedReading> _speedReadings = [];
    private FrameworkElement? _compactSpeed;
    private bool _speedHooked, _speedShowName;
    private const double SpeedNameEvery = 20, SpeedNameFor = 3;
    private long _speedDemoStart;
    private int _speedDemoStep;
    // One orb of the row. Kept across the row's rebuilds, so its motion and effects go on instead of starting again from 0.
    private sealed class SpeedReading(SpeedOrbDef def)
    {
        public SpeedOrbDef Def = def;
        public readonly SpeedOrb Orb = new() { VerticalAlignment = VerticalAlignment.Center };
        public TextBlock Figure = new(), Unit = new(), Name = new();
        public FrameworkElement Reading = new Border();
        public readonly SpeedTierTracker Tiers = new();
        public readonly SpeedPeakDetector Peaks = new();
        public int Length, BuiltLength;
        public long ShrinkSince, Requests, Output, ActiveMs = Environment.TickCount64;
        public bool Built, Hidden, Faded;
        public FrameworkElement? Part;
    }

    private FrameworkElement? CompactAgentSpeed(double scale, bool vertical = false)
    {
        _compactSpeed = null;
        if (!Settings.ShowsAgentSpeed(EffectiveStyle)) { _speedTimer.Stop(); _speedReadings.Clear(); return null; }
        _app.EnsureSpeedWatcher();
        if (!_speedHooked) { _speedTimer.Tick += (_, _) => TickSpeed(); _speedHooked = true; }
        if (!_speedTimer.IsEnabled) _speedTimer.Start();
        var defs = Settings.SpeedOrbs;
        foreach (var gone in _speedReadings.Keys.Where(id => defs.All(d => d.Id != id)).ToList()) _speedReadings.Remove(gone);
        foreach (var def in defs) if (!_speedReadings.ContainsKey(def.Id)) _speedReadings[def.Id] = new SpeedReading(def);
        if (defs.All(d => _speedReadings[d.Id].Hidden)) return null;

        // The orb is as large as the quota and monitor rings; its aura, waves and rays spill past it. Beside it the figure and its
        // unit, in the type of the system readings and the weather (CompactScreenTime): the figure is as wide as its digits, so
        // nothing moves while it counts.
        var side = CompactMusicLayout.StatusRingSize(Settings.QuotaRingStyle, scale);
        double textSize = CompactMusicLayout.CollapsedTextSize(Settings.QuotaRingStyle, scale, CompactFigureSize);
        var face = Fonts.Face(UiFontRole.Panel);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var row = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        foreach (var def in defs)
        {
            var r = _speedReadings[def.Id];
            r.Def = def;
            (r.Orb.Parent as Panel)?.Children.Remove(r.Orb);
            if (r.Hidden) { r.Part = null; r.BuiltLength = 0; continue; }
            r.Orb.Side = side; r.Orb.OrbStyle = def.Style; r.Orb.Intensity = Settings.SpeedIntensity; r.Orb.Animate = Settings.Animations;
            r.Figure = WeatherText("", textSize); r.Unit = WeatherText("", textSize);
            foreach (var text in new[] { r.Figure, r.Unit }) { text.FontFamily = face.FontFamily; text.FontWeight = FontWeights.Normal; }
            r.Unit.Foreground = UI.Brush(Look.Secondary);
            r.Unit.FontSize = textSize * 0.56;
            // The figure stands level with the middle of the ring, as the readings of the system monitor do; its unit, small,
            // follows it on the same baseline.
            r.Figure.TextAlignment = TextAlignment.Right;
            r.Figure.VerticalAlignment = r.Unit.VerticalAlignment = vertical ? VerticalAlignment.Center : VerticalAlignment.Bottom;
            r.Unit.Margin = vertical ? new Thickness(0) : new Thickness(2 * scale, 0, 0, Descent(face, textSize) - Descent(face, r.Unit.FontSize));
            var figures = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { r.Figure, r.Unit } };
            r.Reading = figures;
            var reading = new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { figures } };
            reading.Margin = vertical ? new Thickness(0, 2 * scale, 0, 0) : new Thickness(5 * scale, 0, 0, 0);
            if (vertical) r.Figure.HorizontalAlignment = r.Unit.HorizontalAlignment = HorizontalAlignment.Center;
            var one = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Children = { r.Orb, reading } };
            if (vertical) r.Orb.HorizontalAlignment = HorizontalAlignment.Center;
            if (row.Children.Count > 0) one.Margin = vertical ? new Thickness(0, 4 * scale, 0, 0) : new Thickness(9 * scale, 0, 0, 0);
            // UpdateSpeed asks for a new row when a figure grows past the one built; while building there is none to compare.
            r.BuiltLength = 0;
            UpdateSpeed(r, Demo() ?? Speed(def));
            if (!r.Built) { r.Orb.Snap(); r.Built = true; }
            r.BuiltLength = r.Length; r.ShrinkSince = 0;
            // Fixed to the width of the digits it shows (every digit as wide as an 8), so counting never moves the row.
            var sample = new TextBlock { FontFamily = face.FontFamily, FontWeight = FontWeights.Normal, FontSize = textSize, Text = System.Text.RegularExpressions.Regex.Replace(r.Figure.Text, @"\d", "8") };
            sample.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            r.Figure.Width = Math.Ceiling(sample.DesiredSize.Width);
            if (!vertical) { CenterDigits(r.Figure, dpi); r.Unit.RenderTransform = r.Figure.RenderTransform; }
            // The source's name, shown in place of the figure now and then: as wide as the figure and its unit, its type shrunk to fit.
            figures.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var room = Math.Max(figures.DesiredSize.Width, 12);
            r.Name = WeatherText(SpeedOrbLabel(def), textSize * 0.85);
            r.Name.FontFamily = face.FontFamily; r.Name.FontWeight = FontWeights.Normal; r.Name.Foreground = UI.Brush(Look.Secondary);
            r.Name.TextAlignment = TextAlignment.Center; r.Name.HorizontalAlignment = HorizontalAlignment.Center; r.Name.TextWrapping = TextWrapping.NoWrap; r.Name.TextTrimming = TextTrimming.None;
            r.Name.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (r.Name.DesiredSize.Width > room) r.Name.FontSize = Math.Max(textSize * 0.6, r.Name.FontSize * room / r.Name.DesiredSize.Width);
            r.Name.MaxWidth = room;
            r.Name.Opacity = _speedShowName ? 1 : 0; figures.Opacity = _speedShowName ? 0 : 1;
            reading.Children.Add(r.Name);
            one.Opacity = r.Faded ? SpeedFadedOpacity : 1;
            r.Part = one;
            row.Children.Add(one);
        }
        row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        row.Width = Math.Ceiling(row.DesiredSize.Width + 2 * scale);
        row.Height = Math.Ceiling(Math.Max(row.DesiredSize.Height, side));
        AutomationProperties.SetName(row, Loc.T("智能体速度", "Agent speed"));
        _compactSpeed = row;
        return row;
    }

    // The orb's source as two letters, to fit where the figure stands: CC Claude Code, CD Claude Desktop, CX Codex; several sources by their number,
    // all of them as "All".
    private static string SpeedOrbLabel(SpeedOrbDef def) => def.Sources.Count switch
    {
        0 => Loc.T("全部", "All"),
        1 => SpeedSourceShort(def.Sources[0]),
        _ => "×" + def.Sources.Count
    };

    private static string SpeedSourceShort(string id) => id switch
    {
        SpeedSources.ClaudeCode => "CC", SpeedSources.ClaudeDesktop => "CD", SpeedSources.Codex => "CX", _ => id.Length > 3 ? id[..3].ToUpperInvariant() : id.ToUpperInvariant()
    };

    // Preview Effects: a 20 s sweep through every tier, on the orbs of the collapsed row.
    internal void StartSpeedDemo()
    {
        _speedDemoStart = Environment.TickCount64; _speedDemoStep = 0; _speedPageDemoStep = 0;
        foreach (var r in _speedReadings.Values) { r.Hidden = false; r.ActiveMs = Environment.TickCount64; }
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
        foreach (var r in _speedReadings.Values)
        {
            if (step != _speedDemoStep && Settings.SpeedPulses && seconds > 1) r.Orb.Pulse(0.7);
            if (_speedDemoStep < 8 && step >= 8 && Settings.SpeedCelebratePeaks) r.Orb.Peak();
        }
        _speedDemoStep = step;
        return SpeedSnapshot.Demo(SpeedDemo.Value(seconds, Settings.SpeedRedline));
    }

    private SpeedSnapshot Speed(SpeedOrbDef def) =>
        _app.Speed.Snapshot(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds(), def.Sources.Count == 0 ? null : def.Counts, def.Id);

    private void TickSpeed()
    {
        if (!Settings.ShowsAgentSpeed(EffectiveStyle)) { _speedTimer.Stop(); return; }
        var showName = Settings.SpeedNames && (Settings.SpeedOrbs.Count > 1 || Settings.SpeedOrbs[0].Sources.Count > 0) && DateTimeOffset.UtcNow.ToUnixTimeSeconds() % (long)SpeedNameEvery < SpeedNameFor;
        if (showName != _speedShowName)
        {
            _speedShowName = showName;
            foreach (var reading in _speedReadings.Values)
            {
                Fade(reading.Name, showName ? 1 : 0); Fade(reading.Reading, showName ? 0 : 1);
            }
        }
        var demo = Demo();
        var snapshots = Settings.SpeedOrbs.Select(def => (def, snapshot: demo ?? Speed(def))).ToList();
        var now = Environment.TickCount64;
        // Each orb goes idle on its own, so one working agent does not keep the others shown.
        var rebuild = false;
        foreach (var (def, snapshot) in snapshots)
        {
            if (!_speedReadings.TryGetValue(def.Id, out var r)) continue;
            if (snapshot.Live >= SpeedHeat.CruiseThreshold || snapshot.Generating > 0) r.ActiveMs = now;
            var idle = (now - r.ActiveMs) / 1000.0 >= SpeedIdleSeconds;
            var hidden = Settings.SpeedIdle == SpeedIdle.Hide && idle;
            if (hidden != r.Hidden) { r.Hidden = hidden; rebuild = true; }
            var faded = Settings.SpeedIdle == SpeedIdle.Fade && idle;
            if (faded == r.Faded) continue;
            r.Faded = faded;
            if (r.Part is null) continue;
            if (Settings.Animations) r.Part.BeginAnimation(OpacityProperty, new DoubleAnimation(faded ? SpeedFadedOpacity : 1, TimeSpan.FromMilliseconds(600)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
            else r.Part.Opacity = faded ? SpeedFadedOpacity : 1;
        }
        if (rebuild) { RenderCompact(); return; }
        foreach (var (def, snapshot) in snapshots)
        {
            if (_speedReadings.TryGetValue(def.Id, out var r)) UpdateSpeed(r, snapshot);
            if (_inRenderCompact) break;
        }
    }

    private void Fade(UIElement element, double to)
    {
        if (Settings.Animations) element.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(300)));
        else element.Opacity = to;
    }

    private void UpdateSpeed(SpeedReading r, SpeedSnapshot snapshot)
    {
        var redline = Settings.SpeedRedline;
        var now = Environment.TickCount64;
        var tier = r.Tiers.Update(snapshot.Live, redline, now);
        r.Orb.Set(snapshot.Live, redline, tier);
        if (Settings.SpeedPulses && snapshot.Today.Requests > r.Requests && r.Requests > 0)
            r.Orb.Pulse(Math.Log10(Math.Max(1, snapshot.Today.Output - r.Output)) / 4);
        r.Requests = snapshot.Today.Requests; r.Output = snapshot.Today.Output;
        if (Settings.SpeedCelebratePeaks && r.Peaks.Update(snapshot.Live, now)) r.Orb.Peak();
        string value, unit;
        if (r.Def.Unit == SpeedUnit.Cost)
        {
            var (amount, symbol) = _app.SpeedMoney(snapshot.CostPerSecondUsd, Shared.ConverterBaseCurrency);
            value = (snapshot.CostKnownShare < 0.995 && amount > 0 ? "≥" : "") + SpeedFormat.Money(amount);
            unit = symbol + "/s";
        }
        else { value = SpeedFormat.Tokens(snapshot.Live); unit = "tok/s"; }
        r.Figure.Text = value; r.Unit.Text = unit;
        r.Length = value.Length;
        // The row is built again when a figure gains a character at once, and when it has stayed shorter for 5 s (so a speed
        // hovering at 99 and 100 does not rebuild it each time).
        if (r.BuiltLength == 0 || _inRenderCompact) return;
        if (r.Length > r.BuiltLength) { RenderCompact(); return; }
        if (r.Length == r.BuiltLength) { r.ShrinkSince = 0; return; }
        if (r.ShrinkSince == 0) r.ShrinkSince = now;
        else if (now - r.ShrinkSince >= 5000) RenderCompact();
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

    // Three significant digits with the same rounding as the upstream dashboard and history.
    public static string Usage(double value)
    {
        var (scaled, suffix) = value >= 999_500_000 ? (value / 1e9, "B") : value >= 999_500 ? (value / 1e6, "M")
            : value >= 999.5 ? (value / 1e3, "k") : (value, "");
        var digits = suffix.Length == 0 ? 0 : Math.Round(scaled, 2, MidpointRounding.AwayFromZero) < 10 ? 2
            : Math.Round(scaled, 1, MidpointRounding.AwayFromZero) < 100 ? 1 : 0;
        return Math.Round(scaled, digits, MidpointRounding.AwayFromZero).ToString("F" + digits, Culture) + suffix;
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
