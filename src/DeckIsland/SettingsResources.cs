using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// "System monitor > DeckIsland's use": the memory and processor time DeckIsland itself takes, with the last minute as a line, and those
// of the helpers that run beside it. Read once a second, only while the page is in view.
public sealed partial class SettingsWindow
{
    internal const int ResourcesPage = 48;

    // The programs DeckIsland runs beside itself, by executable.
    private static (string Image, string Name)[] Helpers =>
    [
        ("DeckIsland.Sensors.exe", Loc.T("传感器服务", "Sensor service")),
        ("DeckIslandTrafficHelper.exe", Loc.T("网络流量助手", "Network traffic helper")),
        ("nvidia-smi.exe", Loc.T("NVIDIA 读数工具", "NVIDIA reader")),
    ];

    private DispatcherTimer? _resourceTimer;
    private Action<List<ProcessSample>>? _showResources;
    private ProcessProvider? _ownUse;
    private bool _readingOwnUse;

    private void ResourcesSettings()
    {
        var memory = new UseChart(Loc.T("内存", "Memory"), "#60A5FA", this);
        var processor = new UseChart(Loc.T("处理器", "Processor"), "#34D399", this);
        var charts = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Tag = NoDivider, Margin = new Thickness(0, 0, -TileGap, 0), Children = { memory.Root, processor.Root } };
        SectionTitle(Loc.T("现在", "Now"), description: Loc.T("内存与任务管理器的数值一致，处理器占整台电脑的比例。包括这个打开的设置窗口。",
            "Memory as Task Manager counts it, processor as a share of the whole PC. This open settings window is included."));
        Group(charts);

        var none = TextLine(Loc.T("没有正在运行的助手程序。", "No helper is running."), 13, TextSecondary); none.Margin = new Thickness(0, 10, 0, 10);
        var helpers = Helpers.Select(helper => (helper.Image, Value: TextLine("", 13, TextSecondary), Row: (FrameworkElement)null!)).ToArray();
        for (int i = 0; i < helpers.Length; i++) { helpers[i].Row = Row(Helpers[i].Name, helpers[i].Value); helpers[i].Row.Visibility = Visibility.Collapsed; }
        SectionTitle(Loc.T("助手程序", "Helpers"), description: Loc.T("在 DeckIsland 之外运行的部分，不计入上面的数值。", "Parts that run outside DeckIsland and are not in the figures above."));
        Group([none, .. helpers.Select(helper => helper.Row)]);

        FrameworkElement Open(string title, string about, int page)
        {
            var open = ActionButton(Loc.T("打开", "Open"), () => ShowPage(page)); open.Style = (Style)FindResource("SettingsOutlineButton");
            System.Windows.Automation.AutomationProperties.SetName(open, Loc.T("打开", "Open") + " " + title);
            return Describe(Row(title, open), about);
        }
        SectionTitle(Loc.T("减少占用", "Use less"), description: Loc.T("对占用影响最大的设置。", "The settings that matter most."));
        Group(Open(Loc.T("资源占用", "Resource use"), Loc.T("“省资源”会尽快回收不用的内存。", "Saver frees unused memory sooner."), 0),
            Open(Loc.T("面板主题", "Panel theme"), Loc.T("液态玻璃会持续绘制面板后面的内容。", "Liquid Glass keeps drawing what is behind the panel."), ThemePage),
            Open(Loc.T("系统监控", "System monitor"), Loc.T("收起时显示的读数会一直读取。", "Readings on the collapsed island are read all the time."), MonitorSettingsPage));

        _showResources = samples =>
        {
            int cores = Environment.ProcessorCount;
            if (samples.FirstOrDefault(sample => sample.Pid == Environment.ProcessId) is { } own)
            {
                memory.Add(own.MemoryBytes, Core.Shelf.Size((long)own.MemoryBytes));
                processor.Add(own.CpuPercent / cores, MonitorFormat.ProcessShare(own.CpuPercent, cores) + "%");
            }
            bool any = false;
            foreach (var (image, value, row) in helpers)
            {
                var running = samples.Where(sample => sample.Name.Equals(image, StringComparison.OrdinalIgnoreCase)).ToList();
                row.Visibility = running.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                any |= running.Count > 0;
                value.Text = $"{Core.Shelf.Size(running.Sum(sample => (long)sample.MemoryBytes))} · {MonitorFormat.ProcessShare(running.Sum(sample => sample.CpuPercent), cores)}%";
            }
            none.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        };
        UpdateResources();
    }

    // Starts or stops the reading as the page comes into view or leaves it.
    private void UpdateResources()
    {
        if (_page != ResourcesPage || !IsVisible || WindowState == WindowState.Minimized) { _resourceTimer?.Stop(); return; }
        _resourceTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => ReadOwnUse(), Dispatcher);
        if (_resourceTimer.IsEnabled && _ownUse is not null) return;
        _resourceTimer.Start();
        ReadOwnUse();
    }

    private void StopResources() { _resourceTimer?.Stop(); _showResources = null; if (!_readingOwnUse) { _ownUse?.Dispose(); _ownUse = null; } }

    private async void ReadOwnUse()
    {
        if (_readingOwnUse || _showResources is not { } show) return;
        _readingOwnUse = true;
        bool first = _ownUse is null;
        var reader = _ownUse ??= new ProcessProvider();
        try
        {
            var samples = await Task.Run(() => reader.Each(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency));
            // The first call has nothing to compare the processor time with.
            if (!first && samples is not null && ReferenceEquals(show, _showResources)) show(samples);
        }
        finally
        {
            _readingOwnUse = false;
            if (_showResources is null) { _ownUse?.Dispose(); _ownUse = null; }
        }
    }

    // A figure over its last minute.
    private sealed class UseChart
    {
        private readonly TextBlock _value;
        private readonly Line _line;
        public Border Root { get; }

        public UseChart(string label, string color, SettingsWindow window)
        {
            _value = window.TextLine("–", 24, window.TextPrimary, FontWeights.Bold); _value.Margin = new Thickness(0, 4, 0, 8);
            _line = new Line(color) { Height = 56 };
            Root = new Border
            {
                Child = new StackPanel { Children = { window.TextLine(label, 12, window.TextSecondary), _value, _line } }, Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, TileGap, TileGap),
                CornerRadius = new CornerRadius(10), Background = UI.Brush(window._palette.Tile), BorderBrush = UI.Brush(window._palette.RowDivider), BorderThickness = new Thickness(1)
            };
        }

        public void Add(double value, string words) { _value.Text = words; _line.Add(value); }

        private sealed class Line(string color) : FrameworkElement
        {
            private readonly List<double> _history = [];
            public void Add(double value)
            {
                _history.Add(value);
                if (_history.Count > SystemSampler.HistoryLength) _history.RemoveAt(0);
                InvalidateVisual();
            }
            // The highest reading stands at four fifths of the height.
            protected override void OnRender(DrawingContext drawing) =>
                MonitorDraw.Sparkline(drawing, new Rect(0, 0, ActualWidth, ActualHeight), _history, Math.Max(_history.DefaultIfEmpty().Max() * 1.25, 1e-6), color, .17);
        }
    }
}
