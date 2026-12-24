using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DeckIsland.Core;
using B = DeckIsland.Core.DockReplacementWindowsButtons;

namespace DeckIsland;

// The one scan of the largest folders and what it found, kept apart from the page: a panel being resized builds its page again.
internal static class FolderScans
{
    private static CancellationTokenSource? _cancel;
    private static readonly Dictionary<string, FolderScan> Found = new(StringComparer.OrdinalIgnoreCase);

    public static string Folder { get; private set; } = "";
    public static bool Running => _cancel is not null;
    public static bool Failed { get; private set; }
    public static int Read { get; private set; }
    public static FolderScan? Result => Found.GetValueOrDefault(Folder);
    /// <summary>On the UI thread: something above changed.</summary>
    public static event Action? Changed;

    public static void Open(string folder) { if (Running) Cancel(); Folder = folder; Failed = false; Changed?.Invoke(); }

    public static void Cancel() { _cancel?.Cancel(); _cancel = null; Changed?.Invoke(); }

    public static void Forget() { if (Running) Cancel(); Found.Clear(); Folder = ""; Failed = false; }

    public static void Scan()
    {
        if (Running || Folder.Length == 0) return;
        var cancel = _cancel = new CancellationTokenSource();
        string folder = Folder;
        Read = 0; Failed = false;
        var ui = Dispatcher.CurrentDispatcher;
        // Its own thread in Windows' background mode, where its disk reads give way to everybody else's.
        new Thread(() =>
        {
            FolderScan? result = null;
            SetThreadPriority(GetCurrentThread(), BackgroundBegin);
            try { result = FolderSizes.Scan(folder, read => ui.BeginInvoke(() => { if (_cancel == cancel) { Read = read; Changed?.Invoke(); } }), cancel.Token); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Debug.WriteLine(ex); }
            ui.BeginInvoke(() =>
            {
                if (_cancel != cancel) return;
                _cancel = null;
                Failed = result is null;
                if (result is not null) Found[folder] = result;
                Changed?.Invoke();
            });
        }) { IsBackground = true, Name = "Folder sizes" }.Start();
        Changed?.Invoke();
    }

    private const int BackgroundBegin = 0x10000;
    [DllImport("kernel32.dll")] private static extern nint GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern bool SetThreadPriority(nint thread, int priority);
}

// The largest folders of a drive or a folder, over the hardware panel's page. Nothing is read until Scan is pressed, and nothing is ever
// changed: a folder can only be gone into or opened in File Explorer.
internal sealed class FolderSizesView : Grid
{
    private readonly PanelLook _look = PanelTheme.Main;
    private readonly StackPanel _head = new() { Orientation = Orientation.Horizontal };
    private readonly Border _body = new();
    private readonly TextBlock _note;

    // open: whether the panel is still on screen, asked after this page leaves it.
    public FolderSizesView(Func<bool> open)
    {
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
        _note = Words("", 11.5, _look.Secondary);
        SetRow(_body, 1); SetRow(_note, 2);
        Children.Add(_head); Children.Add(_body); Children.Add(_note);
        if (FolderScans.Folder.Length == 0 && Drives().FirstOrDefault() is { } first) FolderScans.Open(first);
        Loaded += (_, _) => { FolderScans.Changed += Draw; Draw(); };
        Unloaded += (_, _) =>
        {
            FolderScans.Changed -= Draw;
            // Built again at another size, the page is back by now; with the panel closed the scan ends.
            Dispatcher.BeginInvoke(() => { if (!open()) FolderScans.Forget(); }, DispatcherPriority.Background);
        };
        Draw();
    }

    private static List<string> Drives()
    {
        try { return [.. DriveInfo.GetDrives().Where(drive => drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady).Select(drive => drive.Name)]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static TextBlock Words(string text, double size, string color, bool strong = false)
    {
        var words = UI.Centered(text, size, color, strong ? FontWeights.SemiBold : null);
        words.HorizontalAlignment = HorizontalAlignment.Left; words.TextTrimming = TextTrimming.CharacterEllipsis;
        return words;
    }

    private void Draw()
    {
        string folder = FolderScans.Folder;
        _head.Children.Clear();
        void Add(FrameworkElement element) { element.VerticalAlignment = VerticalAlignment.Center; element.Margin = new Thickness(0, 0, 6, 0); _head.Children.Add(element); }
        if (Path.GetDirectoryName(folder) is { Length: > 0 } parent)
        {
            Add(AgendaDraw.IconButton(_look, "M15 5l-7 7 7 7", Loc.T("返回上一级", "Up one folder"), () => FolderScans.Open(parent)));
            var path = Words(folder, 12.5, _look.Primary, strong: true); path.MaxWidth = 260; path.ToolTip = folder;
            Add(path);
        }
        else foreach (string drive in Drives()) Add(AgendaDraw.Pill(_look, drive.TrimEnd('\\'), () => FolderScans.Open(drive), main: drive == folder));
        if (folder.Length > 0)
            Add(FolderScans.Running ? AgendaDraw.Pill(_look, Loc.T("取消", "Cancel"), FolderScans.Cancel)
                : AgendaDraw.Pill(_look, FolderScans.Result is null ? Loc.T("扫描", "Scan") : Loc.T("重新扫描", "Scan again"), FolderScans.Scan));

        var result = FolderScans.Running ? null : FolderScans.Result;
        _body.Child = result is null || result.Largest.Count == 0 ? null : List(result);
        _note.Text = FolderScans.Running ? Loc.T($"正在扫描… 已读取 {FolderScans.Read:N0} 个文件夹", $"Scanning… {FolderScans.Read:N0} folders read")
            : FolderScans.Failed ? Loc.T("扫描没有成功。", "The scan did not work.")
            : result is null ? Loc.T("显示最大的十个文件夹。不会打开、更改或删除任何文件。", "Shows the ten largest folders. No file is opened, changed or deleted.")
            : result.Largest.Count == 0 && result.Unreadable > 0 ? Loc.T("无法读取此文件夹。", "This folder can't be read.")
            : Loc.T($"约 {Size(result.Bytes)}", $"About {Size(result.Bytes)} in all")
                + (result.Unreadable > 0 ? Loc.T($"，{result.Unreadable:N0} 个文件夹无法读取", $"; {result.Unreadable:N0} {(result.Unreadable == 1 ? "folder" : "folders")} could not be read") : "");
    }

    private static string Size(long bytes) => B.Size(bytes, CultureInfo.CurrentCulture);

    private ScrollViewer List(FolderScan result)
    {
        var rows = new StackPanel();
        double most = Math.Max(1, result.Largest[0].Bytes);
        foreach (var folder in result.Largest)
        {
            var line = new Grid { Height = 24 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            var name = Words(folder.Name, 12.5, _look.Primary); name.Margin = new Thickness(8, 0, 10, 0);
            double share = folder.Bytes / most;
            var bar = new Grid { Height = 6, VerticalAlignment = VerticalAlignment.Center };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
            var track = new Border { CornerRadius = new CornerRadius(3), Background = UI.Brush(_look.Fill) }; SetColumnSpan(track, 2);
            bar.Children.Add(track); bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = UI.Brush(_look.Accent) });
            var size = Words(Size(folder.Bytes), 12, _look.Secondary); size.HorizontalAlignment = HorizontalAlignment.Right; size.Margin = new Thickness(0, 0, 8, 0);
            SetColumn(bar, 1); SetColumn(size, 2);
            line.Children.Add(name); line.Children.Add(bar); line.Children.Add(size);
            var into = AgendaDraw.Face(_look, line, $"{folder.Name}, {Size(folder.Bytes)}", () => FolderScans.Open(folder.Path), 26, 6, new Thickness(0));
            into.HorizontalContentAlignment = HorizontalAlignment.Stretch; into.ToolTip = folder.Path;
            var open = AgendaDraw.IconButton(_look, "M14 4h6v6M20 4l-9 9M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5", Loc.T("在文件资源管理器中打开", "Open in File Explorer"), () => Explore(folder.Path));
            var row = new DockPanel { Height = 26 };
            DockPanel.SetDock(open, Dock.Right);
            row.Children.Add(open); row.Children.Add(into);
            rows.Children.Add(row);
        }
        return new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    }

    private static void Explore(string folder)
    {
        string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try { Process.Start(new ProcessStartInfo(explorer) { ArgumentList = { folder } })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { Debug.WriteLine(ex); }
    }
}
