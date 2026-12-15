using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

public partial class MainWindow
{
    private Border MonitorWidget(Border frame, bool detailed)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(0);
        var colors = MonitorThemeColors.For(Settings, Look);
        var metrics = new UniformGrid { Columns = 3 };
        var cpu = AddMetric("CPU", colors.Performance);
        var gpu = AddMetric("GPU", colors.Gpu);
        var ram = AddMetric("RAM", colors.Memory);
        var traffic = new UniformGrid { Columns = 2 };
        var down = AddRate("M12 3V21M5 14L12 21L19 14", colors.Download);
        var up = AddRate("M12 21V3M5 10L12 3L19 10", colors.Upload);
        var divider = new Border { Height = 1, Margin = new Thickness(5, 6, 5, 4), Background = UI.Brush(Look.Hairline) };
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { metrics, divider, traffic } };
        string title = WidgetLayout.Name(WidgetKind.Monitor);
        var link = WidgetSurface(body, title, () =>
        {
            if (detailed) SelectPage(DeckPage.Monitor);
            else _app.OpenSettingsPage(SettingsWindow.MonitorSettingsPage);
        }, frame.CornerRadius);
        link.Padding = new Thickness(9, 5, 9, 5);
        frame.Child = link;

        // CPU and GPU history come from the sampler. Keep only actual RAM readings while this card is shown.
        var memoryHistory = new Queue<double>(SystemSampler.HistoryLength);
        MonitorSnapshot? sampled = null;
        _widgetUpdates.Add(() =>
        {
            var snapshot = _app.Monitor?.Latest;
            var processor = snapshot?.Cpu.OrDefault;
            var graphics = snapshot?.Gpu.OrDefault;
            var memory = snapshot?.Memory.OrDefault;
            var network = snapshot?.Network.OrDefault;
            double? cpuHeat = Settings.MonitorTemperatures ? processor?.Temperature : null;
            double? gpuHeat = Settings.MonitorTemperatures ? graphics?.Temperature : null;
            Show(cpu.Value, processor?.Usage);
            Show(gpu.Value, graphics?.Usage);
            Show(ram.Value, memory?.UsedFraction, memory?.Level);
            cpu.Detail.Text = Degrees(cpuHeat);
            gpu.Detail.Text = Degrees(gpuHeat);
            cpu.Detail.Foreground = UI.Brush(cpuHeat is { } c ? colors.Level(Temperatures.OfCpu(c), Look.Secondary) : Look.Secondary);
            gpu.Detail.Foreground = UI.Brush(gpuHeat is { } g ? colors.Level(Temperatures.OfGpu(g), Look.Secondary) : Look.Secondary);
            ram.Detail.Text = memory is null ? "" : $"{MonitorFormat.GigabytesCompact(memory.Used)} GB";
            down.Text = Rate(network?.DownBytesPerSecond);
            up.Text = Rate(network?.UpBytesPerSecond);
            string summary = $"CPU  {cpu.Value.Text}  {cpu.Detail.Text}\nGPU  {gpu.Value.Text}  {gpu.Detail.Text}\nRAM  {ram.Value.Text}"
                + (memory is null ? "" : $"  {MonitorFormat.Gigabytes(memory.Used)} / {MonitorFormat.Gigabytes(memory.Total)} GB")
                + $"\n{Loc.T("下载", "Download")}  {down.Text}    {Loc.T("上传", "Upload")}  {up.Text}";
            AutomationProperties.SetName(link, $"{title} · {summary}");
            link.ToolTip = summary;

            if (ReferenceEquals(sampled, snapshot)) return;
            if (memory is null || sampled is null || snapshot!.Time - sampled.Time > TimeSpan.FromSeconds(5))
                memoryHistory.Clear();
            if (memory is not null)
            {
                if (memoryHistory.Count == SystemSampler.HistoryLength) memoryHistory.Dequeue();
                memoryHistory.Enqueue(memory.UsedFraction);
            }
            sampled = snapshot;
            cpu.Chart.SetHistory(snapshot?.CpuHistory ?? [], processor?.Usage);
            gpu.Chart.SetHistory(snapshot?.GpuHistory ?? [], graphics?.Usage);
            ram.Chart.SetHistory(memoryHistory.ToArray(), memory?.UsedFraction);
        });
        return frame;

        static string Degrees(double? temperature) => temperature is { } t ? Temperatures.Format(t) + Temperatures.Unit : "";
        static string Rate(double? rate) => rate is { } value ? MonitorFormat.Rate(value).Text : "—";

        void Show(TextBlock text, double? share, MemoryLevel? level = null)
        {
            text.Text = share is { } value ? $"{MonitorFormat.Percent(value)}%" : "—";
            text.Foreground = UI.Brush(share is { } fraction ? colors.Level(level ?? ReadingLevels.OfShare(fraction), Look.Primary) : Look.Tertiary);
        }

        (TextBlock Value, TextBlock Detail, WidgetSparkline Chart) AddMetric(string name, string color)
        {
            var label = WeatherText(name, 11);
            label.FontWeight = FontWeights.SemiBold;
            label.Foreground = UI.Brush(Look.Readable(color, 4.5));
            var detail = WeatherText("", 10);
            detail.Foreground = UI.Brush(Look.Secondary);
            detail.Margin = new Thickness(4, 0, 0, 0);
            detail.TextAlignment = TextAlignment.Right;
            var header = new Viewbox { StretchDirection = StretchDirection.DownOnly, Height = 15,
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { label, detail } } };
            var value = WeatherText("—", 19);
            value.FontWeight = FontWeights.SemiBold;
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            var chart = new WidgetSparkline(color) { Height = 21, ClipToBounds = true, IsHitTestVisible = false };
            metrics.Children.Add(new StackPanel { Margin = new Thickness(5, 0, 5, 0), Children = { header, value, chart } });
            return (value, detail, chart);
        }

        TextBlock AddRate(string glyph, string color)
        {
            var arrow = AgendaDraw.CentredIcon(glyph, 14, color);
            var rate = WeatherText("—", 12);
            rate.FontWeight = FontWeights.SemiBold;
            rate.Margin = new Thickness(4, 0, 0, 0);
            Typography.SetNumeralAlignment(rate, FontNumeralAlignment.Tabular);
            var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { arrow, rate } };
            traffic.Children.Add(new Viewbox { Height = 18, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(3, 0, 3, 0), Child = line });
            return rate;
        }
    }

    private sealed class WidgetSparkline(string color) : FrameworkElement
    {
        private IReadOnlyList<double> _history = [];

        public void SetHistory(IReadOnlyList<double> history, double? current)
        {
            _history = current is not { } value ? [] : history.Count == 0 ? [value] : history;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            if (ActualWidth < 10 || ActualHeight < 6 || _history.Count == 0) return;
            var plot = new Rect(2, 1, ActualWidth - 4, ActualHeight - 2);
            MonitorDraw.Sparkline(drawing, plot, _history, 1, color, .17);
            double y = plot.Bottom - 1 - Math.Clamp(_history[^1], 0, 1) * (plot.Height - 2);
            drawing.DrawEllipse(UI.Brush(color), null, new Point(plot.Right, y), 2, 2);
        }
    }
}
