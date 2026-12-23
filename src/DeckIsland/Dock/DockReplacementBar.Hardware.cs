using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using H = DeckIsland.Core.DockReplacementHardware;

namespace DeckIsland;

// The hardware and system widgets (Step 25), after Crest's ReadingFaces, DiskFaces and SystemFaces: Hardware (dials, bars, the CPU's
// line, the network's line), Disk (the system drive, all, the fullest), Top apps (by CPU, by memory), Battery (ring, cells, gauge, dots,
// classic), Temperatures (the last 10 minutes, fans) and Device batteries (the lowest, all). The readings are DeckIsland's own
// (App.Monitor, App.Devices), read only while one of these is on a bar (App.PresentBarWidgets). With nothing to show, a widget draws
// its icon dimmed, as Crest's.
internal sealed partial class DockReplacementBar
{
    private static readonly Brush Yellow = Frozen(Color.FromRgb(0xFF, 0xD6, 0x0A)), Red = Frozen(Color.FromRgb(0xFF, 0x45, 0x3A)), Green = Frozen(Color.FromRgb(0x30, 0xD1, 0x58));
    private static readonly (Brush OnDark, Brush OnLight) LoadCpu = (UI.Brush("#FF6961"), UI.Brush("#B62924")),
        LoadMemory = (UI.Brush("#AE8BFA"), UI.Brush("#6840A9")), LoadGpu = (UI.Brush("#2DC6A7"), UI.Brush("#007560")),
        LoadDownload = (UI.Brush("#38BEF5"), UI.Brush("#006D9D")), LoadUpload = (UI.Brush("#F472BC"), UI.Brush("#AB286B"));

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private readonly HashSet<string> _hardwareShown = [];
    private IReadOnlyList<double?> _cpuTemps = [], _gpuTemps = [];
    private DateTime _tempAt;

    private Brush Level(int level) => _highContrast ? _ink : level switch { 2 => Red, 1 => Yellow, _ => _ink };
    private double K => _widgetFactor;
    private string Variant(string id) => _sampleVariant ?? DockReplacementWidgetGallery.VariantOf(_settings.WidgetVariants, id) ?? "";

    private static bool IsHardware(string id) => id is "readings" or "disk" or "processes" or "battery" or "temps" or "cpuram" or "bluetooth";

    // A widget whose face follows the readings: drawn again on each reading (or each device change), its icon dimmed while it has none.
    private FrameworkElement HardwareItem(string id)
    {
        var host = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        var face = new Border { Padding = new Thickness(8, 0, 8, 0), Height = Height, Child = host, Background = Brushes.Transparent };
        var button = BarButton(DockItemInfo.Name(id), face);
        void Draw()
        {
            var (body, words) = HardwareFace(id);
            host.Content = body ?? new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = Symbols, FontSize = _icon * 0.75, Foreground = _ink, Opacity = DockReplacementWindowsButtons.Dim };
            AutomationProperties.SetName(button, words is null ? DockItemInfo.Name(id) : $"{DockItemInfo.Name(id)}: {words}");
            button.ToolTip = words;
        }
        bool pulse = id == "readings" && Variant(id) == "netcard";
        void OnPulse() => Dispatcher.BeginInvoke(Draw, DispatcherPriority.Background);
        void OnReading(MonitorSnapshot s) { if (pulse) return; if (id == "temps") RecordTemps(s); Dispatcher.BeginInvoke(Draw, DispatcherPriority.Background); }
        void OnDevices() => Dispatcher.BeginInvoke(Draw, DispatcherPriority.Background);
        button.Loaded += (_, _) =>
        {
            Host.MonitorUpdated += OnReading;
            if (pulse) { NetworkPulse.Updated += OnPulse; NetworkPulse.Watch(); }
            Host.DevicesChanged += OnDevices;
            _hardwareShown.Add(id);
            Host.PresentBarWidgets(this, _hardwareShown);
            Draw();
        };
        button.Unloaded += (_, _) =>
        {
            Host.MonitorUpdated -= OnReading;
            if (pulse) { NetworkPulse.Updated -= OnPulse; NetworkPulse.Unwatch(); }
            Host.DevicesChanged -= OnDevices;
            _hardwareShown.Remove(id);
            Host.PresentBarWidgets(this, _hardwareShown.Count > 0 ? _hardwareShown : null);
        };
        Draw();
        return _tiles ? Surface(button, TileRadius()) : button;
    }

    private (FrameworkElement? Body, string? Words) HardwareFace(string id)
    {
        if (id == "readings" && Variant(id) == "netcard") return NetworkCard();
        var s = _sample ? SampleMonitor : Host.Monitor?.Latest;
        return id switch
        {
            "readings" => s is null ? (null, null) : ReadingsFace(s),
            "disk" => s is null ? (null, null) : DiskFace(s),
            "processes" => s is null ? (null, null) : TopAppsFace(s),
            "battery" => BatteryFace(s),
            "temps" => TempsFace(s),
            "cpuram" => CpuRamFace(s),
            "bluetooth" => BluetoothFace(),
            _ => (null, null),
        };
    }

    // ---- Hardware ----

    private (FrameworkElement?, string?) ReadingsFace(MonitorSnapshot s)
    {
        var parts = new List<(string Letter, double? Share)>
        {
            ("C", _settings.ReadCpu ? s.Cpu.OrDefault?.Usage : null), ("M", _settings.ReadRam ? s.Memory.OrDefault?.UsedFraction : null),
            ("G", _settings.ReadGpu ? s.Gpu.OrDefault?.Usage : null),
        }.Where(p => p.Share is not null).Select(p => (p.Letter, Share: p.Share!.Value * 100)).ToList();
        string words = string.Join(", ", parts.Select(p => $"{Long(p.Letter)} {Math.Round(p.Share)}%"));
        var row = Row(6);
        switch (Variant("readings"))
        {
            case "bars" when parts.Count > 0:
                var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (var (letter, share) in parts)
                {
                    var line = Row(4 * K);
                    line.Margin = new Thickness(0, parts.Count > 2 ? 1 : 2, 0, parts.Count > 2 ? 1 : 2);
                    var ink = LoadInk(letter);
                    line.Children.Add(Small(letter, 8, ink, FontWeights.Bold, 6));
                    line.Children.Add(Meter(share / 100, 34 * K, 4 * K, ink));
                    column.Children.Add(line);
                }
                row.Children.Add(column);
                return (row, words);
            case "line" when s.Cpu.OrDefault is { } cpu:
                double cpuShare = cpu.Usage * 100;
                // The ring is only the CPU's mark here: its figure follows the line, as Crest's.
                row.Children.Add(Dial("C", cpuShare, figure: false));
                row.Children.Add(Line(H.LinePoints([.. s.CpuHistory.TakeLast(H.SparkPoints).Select(v => (double?)(v * 100))], 100), LoadInk("C"), null));
                row.Children.Add(Small($"{Math.Round(cpuShare)}%", 11, Level(H.OfShare(cpuShare)), FontWeights.Medium, 30 * K));
                foreach (var (letter, share) in parts.Where(p => p.Letter != "C")) row.Children.Add(Dial(letter, share));
                return (row, words);
            case "net" when s.Network.OrDefault is { } net:
                var down = s.DownHistory.TakeLast(H.SparkPoints).Select(v => (double?)v).ToList();
                var up = s.UpHistory.TakeLast(H.SparkPoints).Select(v => (double?)v).ToList();
                double max = H.NetMax(down, up);
                row.Children.Add(Line(H.LinePoints(down, max), LoadInk("↓"), H.LinePoints(up, max), LoadInk("↑")));
                row.Children.Add(LoadRate("↓", net.DownBytesPerSecond));
                row.Children.Add(LoadRate("↑", net.UpBytesPerSecond));
                foreach (var (letter, share) in parts) row.Children.Add(Dial(letter, share));
                return (row, $"{Loc.T("下载", "Download")} {Rate(net.DownBytesPerSecond)}/s, {Loc.T("上传", "Upload")} {Rate(net.UpBytesPerSecond)}/s");
        }
        // NET on: download and upload as readings before the dials, as Crest's.
        bool showNet = _settings.ReadNet && s.Network.OrDefault is not null;
        if (parts.Count == 0 && !showNet) return (null, null);
        if (showNet && s.Network.OrDefault is { } rates)
        {
            row.Children.Add(LoadRate("↓", rates.DownBytesPerSecond));
            row.Children.Add(LoadRate("↑", rates.UpBytesPerSecond));
            words = string.Join(", ", new[] { $"{Loc.T("下载", "Download")} {Rate(rates.DownBytesPerSecond)}/s, {Loc.T("上传", "Upload")} {Rate(rates.UpBytesPerSecond)}/s", words }.Where(w => w.Length > 0));
        }
        foreach (var (letter, share) in parts) row.Children.Add(Dial(letter, share));
        return (row, words);
    }

    private static string Long(string letter) => letter switch { "C" => "CPU", "M" => Loc.T("内存", "Memory"), _ => "GPU" };
    private static string Rate(double bytes) => bytes >= 1e6 ? (bytes / 1e6).ToString(bytes >= 1e7 ? "0" : "0.0", CultureInfo.CurrentCulture) + "M"
        : (bytes / 1e3).ToString("0", CultureInfo.CurrentCulture) + "K";

    private Brush LoadInk(string mark)
    {
        if (_highContrast) return _ink;
        return OnBar(mark switch
        {
            "C" => LoadCpu, "M" => LoadMemory, "G" => LoadGpu, "↓" => LoadDownload, "↑" => LoadUpload, _ => (_ink, _ink),
        });
    }

    /// <summary>The one of the two that reads on the bar's own background.</summary>
    private Brush OnBar((Brush OnDark, Brush OnLight) ink) => 0.2126 * _tint.ScR + 0.7152 * _tint.ScG + 0.0722 * _tint.ScB > 0.3 ? ink.OnLight : ink.OnDark;

    private TextBlock LoadRate(string arrow, double bytes)
    {
        var label = Small("", 11, _ink, FontWeights.Medium);
        label.Inlines.Add(new Run(arrow) { Foreground = LoadInk(arrow) });
        label.Inlines.Add(Rate(bytes));
        return label;
    }

    // The ring identifies the metric. The percentage still shows its warning color.
    private FrameworkElement Dial(string letter, double share, bool figure = true)
    {
        var ink = LoadInk(letter);
        double d = 16 * K;
        var dial = new Grid { Width = d, Height = d };
        dial.Children.Add(new Ellipse { Stroke = ink, StrokeThickness = 2 * K, Opacity = 0.25 });
        dial.Children.Add(Arc(d, 2 * K, share / 100, ink));
        dial.Children.Add(Small(letter, 7.5, ink, FontWeights.Bold));
        var row = Row(3 * K);
        row.Children.Add(dial);
        if (figure) row.Children.Add(Small($"{Math.Round(share)}%", 11, Level(H.OfShare(share)), FontWeights.Medium, 28 * K));
        return row;
    }

    // An arc from the top, clockwise, over `share` of the ring.
    private static Shape Arc(double size, double thickness, double share, Brush ink)
    {
        share = Math.Clamp(share, 0, 0.9999);
        double r = (size - thickness) / 2, c = size / 2, a = share * 2 * Math.PI;
        var figure = new PathFigure { StartPoint = new Point(c, c - r), IsClosed = false };
        figure.Segments.Add(new ArcSegment(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise, true));
        return new System.Windows.Shapes.Path
        {
            Data = new PathGeometry([figure]), Stroke = ink, StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = size, Height = size,
        };
    }

    // A line in a 40 x 16 box over its faint area; `behind` a fainter second line (the upload, the GPU).
    private FrameworkElement Line(IReadOnlyList<(double X, double Y)> points, Brush ink, IReadOnlyList<(double X, double Y)>? behind, Brush? behindInk = null)
    {
        double w = 40, h = 16;
        var canvas = new Canvas { Width = w, Height = h, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center };
        if (points.Count > 1)
        {
            var area = new Polygon { Fill = ink, Opacity = 0.15 };
            area.Points.Add(new Point(points[0].X, h));
            foreach (var p in points) area.Points.Add(new Point(p.X, p.Y));
            area.Points.Add(new Point(points[^1].X, h));
            canvas.Children.Add(area);
        }
        if (behind is { Count: > 1 }) canvas.Children.Add(Poly(behind, behindInk ?? ink, 1.25, 0.55));
        if (points.Count > 1) canvas.Children.Add(Poly(points, ink, 1.5, 1));
        return canvas;
    }

    private static Polyline Poly(IReadOnlyList<(double X, double Y)> points, Brush ink, double thickness, double opacity) => new()
    {
        Points = [.. points.Select(p => new Point(p.X, p.Y))], Stroke = ink, StrokeThickness = thickness, Opacity = opacity,
        StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
    };

    // A bar `width` wide filled to `share`, on its faint track.
    private static FrameworkElement Meter(double share, double width, double height, Brush ink)
    {
        var track = new Grid { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(height / 2), Background = ink, Opacity = 0.25 });
        track.Children.Add(new Border { CornerRadius = new CornerRadius(height / 2), Background = ink, Width = Math.Clamp(share, 0, 1) * width, HorizontalAlignment = HorizontalAlignment.Left });
        return track;
    }

    private static StackPanel Row(double gap) => new GapRow(gap);

    // A row whose children stand `gap` apart, as Crest's flex gap.
    private sealed class GapRow : StackPanel
    {
        private readonly double _gap;
        public GapRow(double gap) { _gap = gap; Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center; }
        protected override void OnVisualChildrenChanged(DependencyObject added, DependencyObject removed)
        {
            base.OnVisualChildrenChanged(added, removed);
            if (added is FrameworkElement f && Children.Count > 1) f.Margin = new Thickness(_gap, f.Margin.Top, f.Margin.Right, f.Margin.Bottom);
        }
    }

    private TextBlock Small(string text, double size, Brush ink, FontWeight? weight = null, double? width = null)
    {
        var block = new TextBlock
        {
            Text = text, FontSize = size * K, Foreground = ink, FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Left,
        };
        block.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        if (width is { } w) block.Width = w;
        return block;
    }

    // ---- Disk ----

    private (FrameworkElement?, string?) DiskFace(MonitorSnapshot s)
    {
        string windows = (Environment.GetFolderPath(Environment.SpecialFolder.Windows) is { Length: >= 2 } w ? w[..2] : "C:").ToUpperInvariant();
        var drives = s.Storage.SelectMany(d => d.Volumes).Where(v => v.Letter.Length > 0)
            .Select(v => new DockDrive(v.Letter.TrimEnd('\\').ToUpperInvariant(), (long)v.Free, (long)v.Total, false, v.Letter.StartsWith(windows, StringComparison.OrdinalIgnoreCase)))
            .Concat((_sample ? [] : WindowsButtons.Removables()).Select(r => new DockDrive(r.Letter, FreeOf(r.Letter), TotalOf(r.Letter), true, false)))
            .GroupBy(d => d.Letter).Select(g => g.First()).ToList();
        var list = H.BarDisks(drives, Variant("disk"));
        if (list.Count == 0) return (null, null);
        var row = Row(8 * K);
        foreach (var d in list)
        {
            var ink = H.LowSpace(d) ? Red : _ink;
            // As wide as its letter and the widest free space, "888 MB", as Crest's.
            double width = Math.Ceiling(new FormattedText($"{d.Letter} 888 MB", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal), 11 * K, _ink, 1).WidthIncludingTrailingWhitespace);
            var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = width };
            cell.Children.Add(Small($"{d.Letter} {H.DiskSize(d.Free, CultureInfo.CurrentCulture)}", 11, ink, FontWeights.Medium));
            ((TextBlock)cell.Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
            var bar = Meter(H.UsedShare(d), width, 3 * K, ink);
            bar.Margin = new Thickness(0, 2, 0, 0);
            cell.Children.Add(bar);
            row.Children.Add(cell);
        }
        return (row, string.Join(", ", list.Select(d => $"{d.Letter} {H.DiskSize(d.Free, CultureInfo.CurrentCulture)} {Loc.T("可用", "free")}")));
    }

    private static long FreeOf(string letter) { try { return new System.IO.DriveInfo(letter).AvailableFreeSpace; } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException) { return 0; } }
    private static long TotalOf(string letter) { try { return new System.IO.DriveInfo(letter).TotalSize; } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException) { return 0; } }

    // ---- Top apps ----

    private (FrameworkElement?, string?) TopAppsFace(MonitorSnapshot s)
    {
        if (s.Processes.OrDefault is not { } list) return (null, null);
        bool ram = Variant("processes") == "ram";
        var apps = (ram ? list.ByMemory : list.Top).Take(3)
            .Select(p => new DockTopApp(p.Name, p.Path, Math.Min(100, p.CpuPercent / Math.Max(1, s.LogicalProcessors)), (long)p.MemoryBytes)).ToList();
        if (apps.Count == 0) return (null, null);
        var row = Row(6 * K);
        double figure = (ram ? 36 : 32) * K;
        foreach (var app in apps)
        {
            if (app.Path is { } path && ProcessIcons.For(path) is null) _ = Task.Run(() => ProcessIcons.Prepare(path));
            var slot = Row(3 * K);
            slot.Children.Add(ProcessIcons.For(app.Path) is { } image
                ? new Image { Source = image, Width = 16 * K, Height = 16 * K }
                : new TextBlock { Text = "", FontFamily = Symbols, FontSize = 13 * K, Foreground = _ink, Width = 16 * K, VerticalAlignment = VerticalAlignment.Center });
            slot.Children.Add(Small(H.AppFigure(app, ram, CultureInfo.CurrentCulture), 11, ram ? _ink : Level(H.OfShare(app.Share)), FontWeights.Medium, figure));
            row.Children.Add(slot);
        }
        return (row, string.Join(", ", apps.Select(a => $"{a.Name} {H.AppFigure(a, ram, CultureInfo.CurrentCulture)}")));
    }

    // ---- Battery ----

    private (FrameworkElement?, string?) BatteryFace(MonitorSnapshot? s)
    {
        var reading = s?.Battery.OrDefault ?? BatteryProvider.Quick().OrDefault;
        if (!(_sample || BatteryProvider.SystemHasBattery) || reading is null) return (null, null);
        int percent = (int)Math.Round(reading.Percent);
        bool charging = reading.State is BatteryState.Charging;
        string v = Variant("battery");
        var ink = percent <= 20 && !charging ? Red : !_sample && QuickSystem.EnergySaverOn() ? Yellow : _ink;
        var row = Row(4 * K);
        row.Children.Add(v switch
        {
            "ring" => RingShape(percent, ink, label: true),
            "cells" => CellsShape(percent, ink),
            "gauge" => GaugeShape(percent, ink),
            "dots" => DotsShape(percent, ink),
            _ => ClassicShape(percent, charging ? Green : ink),
        });
        if (H.BatteryFigured(v, _settings.BatteryPercentage)) row.Children.Add(Small($"{percent}%", 11, ink, FontWeights.Medium, 30 * K));
        if (charging && v != "classic") row.Children.Add(new TextBlock { Text = "", FontFamily = Symbols, FontSize = 9 * K, Foreground = ink, VerticalAlignment = VerticalAlignment.Center });
        return (row, charging ? Loc.T($"电池 {percent}%，正在充电", $"Battery {percent}%, charging") : Loc.T($"电池 {percent}%", $"Battery {percent}%"));
    }

    private FrameworkElement RingShape(int? percent, Brush ink, bool label)
    {
        double d = 22 * K;
        var ring = new Grid { Width = d, Height = d, VerticalAlignment = VerticalAlignment.Center };
        ring.Children.Add(new Ellipse { Stroke = ink, StrokeThickness = 2.5 * K, Opacity = 0.25 });
        if (percent > 0) ring.Children.Add(Arc(d, 2.5 * K, (percent ?? 0) / 100.0, ink));
        if (label) ring.Children.Add(Small(percent?.ToString(CultureInfo.CurrentCulture) ?? "-", 8, ink, FontWeights.Bold));
        return ring;
    }

    private FrameworkElement CellsShape(int percent, Brush ink)
    {
        var canvas = new Canvas { Width = 28, Height = 13, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center };
        canvas.Children.Add(Placed(new Rectangle { Width = 24.5, Height = 11.5, RadiusX = 3, RadiusY = 3, Stroke = ink, StrokeThickness = 1.5, Opacity = 0.5 }, 0.75, 0.75));
        canvas.Children.Add(Placed(new Rectangle { Width = 2, Height = 5, RadiusX = 1, RadiusY = 1, Fill = ink, Opacity = 0.5 }, 26, 4));
        int lit = H.BatteryLit(percent, 5);
        for (int i = 0; i < 5; i++)
            canvas.Children.Add(Placed(new Rectangle { Width = 3.4, Height = 8, RadiusX = 1, RadiusY = 1, Fill = ink, Opacity = i < lit ? 1 : 0.18 }, 2.5 + i * 4.4, 2.5));
        return canvas;
    }

    private FrameworkElement GaugeShape(int percent, Brush ink)
    {
        var canvas = new Canvas { Width = 26, Height = 15, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center };
        Geometry Half(double share)
        {
            double a = Math.PI * (1 - share), r = 10.75;
            var f = new PathFigure { StartPoint = new Point(2.25, 13) };
            f.Segments.Add(new ArcSegment(new Point(13 + r * Math.Cos(a), 13 - r * Math.Sin(a)), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
            return new PathGeometry([f]);
        }
        canvas.Children.Add(new System.Windows.Shapes.Path { Data = Half(1), Stroke = ink, StrokeThickness = 2.5, Opacity = 0.25, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        if (percent > 0) canvas.Children.Add(new System.Windows.Shapes.Path { Data = Half(Math.Min(percent, 100) / 100.0), Stroke = ink, StrokeThickness = 2.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        canvas.Children.Add(new System.Windows.Shapes.Line
        {
            X1 = 13, Y1 = 13, X2 = 13, Y2 = 5, Stroke = _ink, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = new RotateTransform(H.NeedleAngle(percent), 13, 13),
        });
        canvas.Children.Add(Placed(new Ellipse { Width = 3.5, Height = 3.5, Fill = _ink }, 11.25, 11.25));
        return canvas;
    }

    private FrameworkElement DotsShape(int percent, Brush ink)
    {
        var canvas = new Canvas { Width = 24, Height = 9, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center };
        int lit = H.BatteryLit(percent, 10);
        for (int i = 0; i < 10; i++)
            canvas.Children.Add(Placed(new Ellipse { Width = 3.5, Height = 3.5, Fill = ink, Opacity = i < lit ? 1 : 0.18 }, 2 + 5 * (i / 2) - 1.75, (i % 2 == 1 ? 2 : 7) - 1.75));
        return canvas;
    }

    // Status's battery at 16: the outline, its nub, and the charge filling it.
    private FrameworkElement ClassicShape(int percent, Brush ink)
    {
        var canvas = new Canvas { Width = 25, Height = 12, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center };
        canvas.Children.Add(Placed(new Rectangle { Width = 22, Height = 11, RadiusX = 3, RadiusY = 3, Stroke = _ink, StrokeThickness = 1, Opacity = 0.45 }, 0.5, 0.5));
        canvas.Children.Add(Placed(new Rectangle { Width = 1.5, Height = 4, RadiusX = 0.75, RadiusY = 0.75, Fill = _ink, Opacity = 0.45 }, 23.25, 4));
        canvas.Children.Add(Placed(new Rectangle { Width = Math.Max(1.5, 19 * Math.Clamp(percent, 0, 100) / 100.0), Height = 8, RadiusX = 1.5, RadiusY = 1.5, Fill = ink }, 2, 2));
        return canvas;
    }

    private static UIElement Placed(UIElement e, double left, double top) { Canvas.SetLeft(e, left); Canvas.SetTop(e, top); return e; }

    // ---- Temperatures ----

    // A point every 15 s, the last 10 minutes, for as long as the widget is on a bar.
    private void RecordTemps(MonitorSnapshot s)
    {
        if (DateTime.UtcNow - _tempAt < H.TempStep) return;
        _tempAt = DateTime.UtcNow;
        _cpuTemps = H.Push(_cpuTemps, s.Cpu.OrDefault?.Temperature, H.TempCount);
        _gpuTemps = H.Push(_gpuTemps, s.Gpu.OrDefault?.Temperature, H.TempCount);
    }

    private (FrameworkElement?, string?) TempsFace(MonitorSnapshot? s)
    {
        double? cpu = s?.Cpu.OrDefault?.Temperature, gpu = s?.Gpu.OrDefault?.Temperature;
        bool showCpu = cpu is not null || _cpuTemps.Any(v => v is not null), showGpu = gpu is not null || _gpuTemps.Any(v => v is not null);
        if (!showCpu && !showGpu) return (null, null);
        var row = Row(10 * K);
        string Fig(double? v) => v is { } x ? $"{Math.Round(x)}°" : "-";
        // Each reading is a thermometer and its figure, the part told by the order (CPU, then GPU) and the words; the thermometer warms with the reading.
        void Reading(double? value, bool isGpu)
        {
            int level = value is { } v ? H.TempLevel(isGpu, v) : 0;
            var mark = Thermometer(level == 0 ? Orange : Level(level));
            var figure = Small(Fig(value), 14, Level(level), FontWeights.SemiBold);
            row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, figure } });
        }
        if (showCpu) Reading(cpu, false);
        if (showGpu) Reading(gpu, true);
        return (row, $"CPU {Fig(cpu)}, GPU {Fig(gpu)}");
    }

    private static readonly Brush Orange = UI.Brush("#FF8A3D");

    // A thermometer: the stem outlined, the bulb and the mercury filled.
    private FrameworkElement Thermometer(Brush ink)
    {
        var grid = new Grid { Width = 11 * K, Height = 17 * K, Margin = new Thickness(0, 0, 3 * K, 0), VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M5.5,1 A2,2 0 0 1 7.5,3 V10.4 A4,4 0 1 1 3.5,10.4 V3 A2,2 0 0 1 5.5,1 Z"), Stroke = ink, StrokeThickness = 1.4,
            Stretch = Stretch.Fill, Width = 11 * K, Height = 17 * K });
        grid.Children.Add(new System.Windows.Shapes.Ellipse { Width = 5.5 * K, Height = 5.5 * K, Fill = ink, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2.2 * K) });
        grid.Children.Add(new System.Windows.Shapes.Rectangle { Width = 1.6 * K, Height = 7 * K, Fill = ink, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 5 * K) });
        return grid;
    }

    // ---- CPU & RAM (LumaBar's bar face: gauge + CPU/RAM) ----

    private static readonly Brush TempWarm = Frozen(Color.FromRgb(0xFF, 0x9F, 0x0A));

    private (FrameworkElement?, string?) CpuRamFace(MonitorSnapshot? s)
    {
        double? heat = s?.Cpu.OrDefault?.Temperature;
        double? cpu = s?.Cpu.OrDefault?.Usage is { } u ? u * 100 : null;
        double? ram = s?.Memory.OrDefault?.UsedFraction is { } m ? m * 100 : null;
        if (heat is null && cpu is null && ram is null) return (null, null);

        string degrees = heat is { } t ? $"{Math.Round(t)}°" : "–";
        var muted = new SolidColorBrush((_ink as SolidColorBrush)?.Color ?? Colors.White) { Opacity = 0.55 };
        muted.Freeze();
        var track = new SolidColorBrush((_ink as SolidColorBrush)?.Color ?? Colors.White) { Opacity = 0.25 };
        track.Freeze();
        var ring = _highContrast ? _ink : heat is null ? track : heat >= 85 ? Red : heat >= 70 ? TempWarm : Green;
        var accent = _highContrast ? _ink : AccentBrush();

        // The ring uses most of the bar. The CPU and RAM rows stay put; only the gauge grows.
        double room = Math.Max(22, Height * 0.88);
        double gauge = room;
        var face = Row(6 * K);
        face.Children.Add(TempGauge(heat, degrees, "CPU", ring, track, muted, gauge));
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(UsageRow("CPU", cpu, accent, muted, track));
        var ramRow = UsageRow("RAM", ram, accent, muted, track);
        ramRow.Margin = new Thickness(0, 2, 0, 0);
        column.Children.Add(ramRow);
        face.Children.Add(column);

        var fit = new Viewbox
        {
            Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
            MaxHeight = room, VerticalAlignment = VerticalAlignment.Center, Child = face,
        };
        string Fig(double? v) => v is { } x ? $"{Math.Round(x)}%" : "–";
        return (fit, $"CPU {degrees}, {Fig(cpu)}, RAM {Fig(ram)}");
    }

    // Horseshoe gauge: 270° open at the bottom, filled from 30 °C to 100 °C; size follows the bar.
    private FrameworkElement TempGauge(double? celsius, string label, string caption, Brush ink, Brush trackInk, Brush muted, double size)
    {
        double thickness = Math.Max(2.25 * K, size * 0.1);
        double share = celsius is { } t ? Math.Clamp((t - 30) / 70.0, 0.02, 1) : 0;
        var gauge = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        gauge.Children.Add(GaugeArc(size, thickness, 1, trackInk));
        if (share > 0) gauge.Children.Add(GaugeArc(size, thickness, share, ink));
        // `size` already includes the bar scale, and Small multiplies by K again.
        double unit = size / Math.Max(K, 0.5);
        var mid = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(thickness + 1, 0, thickness + 1, 0), IsHitTestVisible = false,
        };
        mid.Children.Add(Small(label, unit * 0.34, _ink, FontWeights.SemiBold));
        var cap = Small(caption, unit * 0.24, muted, FontWeights.SemiBold);
        cap.Margin = new Thickness(0, 0, 0, 0);
        mid.Children.Add(cap);
        gauge.Children.Add(mid);
        return gauge;
    }

    // Arc from 7:30 clockwise over `share` of the 270° gauge, so the gap stays at the bottom.
    private static Shape GaugeArc(double size, double thickness, double share, Brush ink)
    {
        share = Math.Clamp(share, 0, 0.9999);
        double r = (size - thickness) / 2, c = size / 2, start = 225 * Math.PI / 180, sweep = share * 0.75 * 2 * Math.PI;
        var figure = new PathFigure
        {
            StartPoint = new Point(c + r * Math.Sin(start), c - r * Math.Cos(start)),
            IsClosed = false,
        };
        figure.Segments.Add(new ArcSegment(
            new Point(c + r * Math.Sin(start + sweep), c - r * Math.Cos(start + sweep)),
            new Size(r, r), 0, sweep > Math.PI, SweepDirection.Clockwise, true));
        return new System.Windows.Shapes.Path
        {
            Data = new PathGeometry([figure]), Stroke = ink, StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = size, Height = size,
        };
    }

    private FrameworkElement UsageRow(string name, double? percent, Brush fill, Brush muted, Brush track)
    {
        var row = Row(6 * K);
        // Same slot widths on every row, so CPU and RAM share one left edge, one bar, and one percent column.
        var label = Small(name, 9, muted, FontWeights.SemiBold, 26 * K);
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextAlignment = TextAlignment.Left;
        label.HorizontalAlignment = HorizontalAlignment.Left;
        row.Children.Add(label);
        double share = percent is { } p ? Math.Clamp(Math.Max(2, p), 0, 100) / 100.0 : 0;
        double barW = 32 * K;
        var meter = new Grid { Width = barW, Height = 3 * K, VerticalAlignment = VerticalAlignment.Center };
        meter.Children.Add(new Border { CornerRadius = new CornerRadius(1.5 * K), Background = track });
        meter.Children.Add(new Border { CornerRadius = new CornerRadius(1.5 * K), Background = fill, Width = share * barW, HorizontalAlignment = HorizontalAlignment.Left });
        row.Children.Add(meter);
        var value = Small(percent is { } v ? $"{Math.Round(v)}%" : "–", 10, _ink, FontWeights.SemiBold, 28 * K);
        value.TextWrapping = TextWrapping.NoWrap;
        value.TextAlignment = TextAlignment.Right;
        value.HorizontalAlignment = HorizontalAlignment.Right;
        row.Children.Add(value);
        return row;
    }

    // ---- Device batteries ----

    private (FrameworkElement?, string?) BluetoothFace()
    {
        // The island's own collapsed part: a ring with the icon and the figure for each device, as in its notch.
        if (!_sample && Host.Deck is { } deck)
        {
            var (strip, words) = deck.DockDeviceStrip(K);
            return strip is null ? (null, null) : (strip, words);
        }
        var all = _sample ? SampleDevices : Host.Devices?.All ?? [];
        var devices = all.Where(d => d.Kind != DeviceKind.Phone)
            .Select(d => new DockBtBattery(d.Key, d.Name, true, d.Percent, d.Kind is DeviceKind.Headphones or DeviceKind.Earbuds or DeviceKind.Speaker)).ToList();
        string v = Variant("bluetooth");
        var shown = H.BtShown(devices, v);
        if (shown.Count == 0) return (null, null);
        string Glyph(DockBtBattery d) => all.FirstOrDefault(x => x.Key == d.Id)?.Kind switch
        {
            DeviceKind.Mouse => "", DeviceKind.Keyboard => "", DeviceKind.Headphones or DeviceKind.Earbuds => "",
            DeviceKind.Controller => "", DeviceKind.Pen => "", DeviceKind.Speaker => "", _ => "",
        };
        var row = Row(4 * K);
        foreach (var d in shown)
        {
            var ink = (d.Battery ?? 0) <= H.BtLow ? Red : _ink;
            var icon = new TextBlock { Text = Glyph(d), FontFamily = Symbols, FontSize = (v == "lowest" ? 14 : 10) * K, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (v == "lowest")
            {
                row.Children.Add(icon);
                row.Children.Add(Small($"{d.Battery}%", 11, ink, FontWeights.Medium, 30 * K));
            }
            else
            {
                var ring = (Grid)RingShape(d.Battery, ink, label: false);
                ring.Children.Add(icon);
                row.Children.Add(ring);
            }
        }
        return (row, string.Join(", ", shown.Select(d => $"{d.Name} {d.Battery}%")));
    }
}
