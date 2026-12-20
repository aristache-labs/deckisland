using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeckIsland.Core;

namespace DeckIsland;

// The panel the Wallpaper widget opens over the bar, after Crest's: a Collection (Wikimedia Commons' featured desktop backgrounds, newest
// first, more as it scrolls) or Your folder, a click on a picture to set it on every screen, the fit and the automatic change.
internal sealed partial class DockReplacementBar
{
    private const double WallWidth = 616, WallHeight = 436, WallTileWidth = 140, WallTileHeight = 79;
    private static readonly Dictionary<string, ImageSource> WallThumbs = [];
    private static bool _wallBusy;
    private FrameworkElement? _wallFrom;

    public void ToggleWallpapers(FrameworkElement from)
    {
        _wallFrom = from;
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("wallpapers", from, (WallWidth + chrome, WallHeight + chrome), WallpaperView, focus: true);
    }

    private FrameworkElement WallpaperView()
    {
        var host = new ContentControl { Width = WallWidth, Height = WallHeight, IsTabStop = false };
        var cancel = new CancellationTokenSource();
        string message = "";
        void Build() => host.Content = WallpaperBody(PanelTheme.Main, cancel.Token, message, text => { message = text; Build(); });
        void Changed() => host.Dispatcher.BeginInvoke(Build);
        host.Loaded += (_, _) => DockWallpapers.Changed += Changed;
        host.Unloaded += (_, _) => { DockWallpapers.Changed -= Changed; cancel.Cancel(); };
        Build();
        return host;
    }

    private FrameworkElement WallpaperBody(PanelLook look, CancellationToken token, string message, Action<string> say)
    {
        var state = DockWallpapers.State;
        bool collection = state.Source != "folder";
        var root = new Grid();
        foreach (double h in new[] { 30, 38, -1, 32, 42 }) root.RowDefinitions.Add(new RowDefinition { Height = h < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(h) });
        var title = UI.Centered(Loc.T("壁纸", "Wallpapers"), 15, look.Primary, FontWeights.SemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Left; title.Margin = new Thickness(2, 0, 0, 0);
        root.Children.Add(title);

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        var tabs = WallSegments([Loc.T("图库", "Collection"), Loc.T("我的文件夹", "Your folder")], collection ? 0 : 1, i => DockWallpapers.Save(DockWallpapers.State with { Source = i == 0 ? "collection" : "folder" }), look);
        head.Children.Add(tabs);
        FrameworkElement side;
        if (collection && DockWallpapers.Key.Length == 0) side = new Border();
        else if (collection)
        {
            var search = new TextBox
            {
                Text = state.Query, Width = 230, Height = 28, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 13,
                Background = UI.Brush("#1AFFFFFF"), Foreground = UI.Brush(look.Primary), CaretBrush = UI.Brush(look.Primary), BorderThickness = new Thickness(0), ToolTip = Loc.T("搜索 Pixabay，回车确认", "Search Pixabay, Enter to go"),
            };
            search.KeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter) return;
                DockWallpapers.Save(DockWallpapers.State with { Query = search.Text.Trim() });
                e.Handled = true;
            };
            var credit = UI.Centered(message.Length > 0 ? message : DockWallpapers.FeedLabel(), 11.5, look.Tertiary);
            credit.Margin = new Thickness(0, 0, 10, 0); credit.TextTrimming = TextTrimming.CharacterEllipsis; credit.MaxWidth = 210;
            side = new StackPanel { Orientation = Orientation.Horizontal, Children = { credit, search } };
        }
        else
        {
            var pick = WallPill(Loc.T("文件夹…", "Folder…"), look, () => ChooseWallFolder());
            pick.HorizontalAlignment = HorizontalAlignment.Right;
            side = pick;
        }
        side.HorizontalAlignment = HorizontalAlignment.Right; side.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(side, 1); head.Children.Add(side);
        Grid.SetRow(head, 1); root.Children.Add(head);

        var tiles = new WrapPanel();
        var scroll = new ScrollViewer { Content = tiles, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        Grid.SetRow(scroll, 2); root.Children.Add(scroll);
        if (collection && DockWallpapers.Key.Length == 0) { scroll.Content = WallKeyCard(look); }
        else if (collection) FillCollection(tiles, scroll, state, look, token, say); else FillFolder(tiles, state, look, token);

        var fit = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        fit.Children.Add(UI.Centered(Loc.T("图片适应", "Picture fit"), 12, look.Tertiary).Also(t => t.Margin = new Thickness(2, 0, 8, 0)));
        string[] fits = ["fill", "fit", "span"];
        fit.Children.Add(WallSegments([Loc.T("填充", "Fill"), Loc.T("适应", "Fit"), Loc.T("跨屏", "Span")], Math.Max(0, Array.IndexOf(fits, state.Fit)), i => DockWallpapers.SetFit(fits[i]), look));
        Grid.SetRow(fit, 3); root.Children.Add(fit);

        var rotation = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        rotation.Children.Add(UI.Centered(Loc.T("自动更换", "Change automatically"), 12, look.Tertiary).Also(t => t.Margin = new Thickness(2, 0, 8, 0)));
        rotation.Children.Add(WallSegments([Loc.T("关", "Off"), Loc.T("15 分钟", "15 min"), Loc.T("1 小时", "1 h"), Loc.T("每天", "Every day")], Math.Max(0, Array.IndexOf(DockWallpapers.Intervals, state.Every)),
            i => DockWallpapers.Save(DockWallpapers.State with { Every = DockWallpapers.Intervals[i] }), look));
        var random = new CheckBox
        {
            Content = Loc.T("随机", "Random"), IsChecked = state.RandomOrder, IsEnabled = state.Every > 0,
            Foreground = UI.Brush(look.Primary), FontSize = 12, Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Loc.T("自动随机选择下一张壁纸。", "Pick the next wallpaper at random during automatic rotation."),
        };
        random.Click += (_, _) => DockWallpapers.Save(DockWallpapers.State with { RandomOrder = random.IsChecked == true });
        rotation.Children.Add(random);
        Grid.SetRow(rotation, 4); root.Children.Add(rotation);
        return root;
    }

    // Pixabay needs a key of the user's own: where to get one, a box for it, and what a plain key reads.
    private FrameworkElement WallKeyCard(PanelLook look)
    {
        var box = new TextBox
        {
            Height = 30, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 13, Background = UI.Brush("#1AFFFFFF"), Foreground = UI.Brush(look.Primary),
            CaretBrush = UI.Brush(look.Primary), BorderThickness = new Thickness(0),
        };
        void Save() { if (box.Text.Trim().Length > 0) DockWallpapers.SetKey(box.Text); }
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Save(); e.Handled = true; } };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        actions.Children.Add(WallPill(Loc.T("保存密钥", "Save key"), look, Save));
        var get = WallPill(Loc.T("获取免费密钥", "Get a free key"), look, () => DeckIsland.Native.WindowsButtons.Open("https://pixabay.com/api/docs/"));
        get.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(get);
        var note = UI.Centered(Loc.T("Pixabay 的图库需要你自己的免费 API 密钥：登录 pixabay.com，在 API 文档页面可以看到。普通密钥下载 1280 像素宽的图片；要原图，在同一页面申请完整 API 权限（免费）。密钥只加密保存在这台电脑上。",
            "Pixabay's pictures need a free API key of your own: sign in at pixabay.com and it is shown on the API documentation page. A plain key downloads 1280 px wide pictures; for the originals, ask Pixabay for full API access on the same page (free). The key is kept encrypted on this PC only."), 12.5, look.Tertiary);
        note.TextWrapping = TextWrapping.Wrap; note.HorizontalAlignment = HorizontalAlignment.Left; note.Margin = new Thickness(0, 0, 0, 12);
        return new StackPanel { Margin = new Thickness(2, 14, 14, 0), Children = { note, UI.Centered("API key", 12, look.Secondary).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(0, 0, 0, 6); }), box, actions } };
    }

    private static FrameworkElement Wrapped(TextBlock text, double margin) { text.Margin = new Thickness(margin, 0, 0, 0); text.TextTrimming = TextTrimming.CharacterEllipsis; return text; }

    private void ChooseWallFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Loc.T("选择壁纸文件夹", "Choose a wallpaper folder") };
        if (dialog.ShowDialog() != true) return;
        DockWallpapers.Save(DockWallpapers.State with { Source = "folder", Folder = dialog.FolderName });
        // The dialog took the focus and may have closed the panel: it comes back with the folder in it.
        if (Panel.OpenKey != "wallpapers" && _wallFrom is { } from) ToggleWallpapers(from);
    }

    private static FrameworkElement WallSegments(string[] labels, int on, Action<int> pick, PanelLook look)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < labels.Length; i++)
        {
            int at = i;
            var cell = new Border
            {
                CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 4, 12, 4), Cursor = System.Windows.Input.Cursors.Hand,
                Background = at == on ? UI.Brush("#33FFFFFF") : Brushes.Transparent, Child = UI.Centered(labels[i], 12.5, at == on ? look.Primary : look.Tertiary, FontWeights.Medium),
            };
            cell.MouseLeftButtonUp += (_, _) => { if (at != on) pick(at); };
            row.Children.Add(cell);
        }
        return new Border { CornerRadius = new CornerRadius(14), Background = UI.Brush("#1AFFFFFF"), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = row };
    }

    private static FrameworkElement WallPill(string text, PanelLook look, Action click)
    {
        var pill = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 5, 14, 5), Background = UI.Brush("#26FFFFFF"), Cursor = System.Windows.Input.Cursors.Hand, Child = UI.Centered(text, 12.5, look.Primary, FontWeights.Medium) };
        pill.MouseLeftButtonUp += (_, _) => click();
        return pill;
    }

    // A picture's tile: the preview (filled in when it arrives), a check on the one in place, a click to set it.
    private static Border WallTile(bool current, string tip, Action click)
    {
        var tile = new Border
        {
            Width = WallTileWidth, Height = WallTileHeight, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(9), ClipToBounds = true, Background = UI.Brush("#1AFFFFFF"),
            Cursor = System.Windows.Input.Cursors.Hand, ToolTip = tip,
        };
        var mark = new Grid { Width = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0), Visibility = current ? Visibility.Visible : Visibility.Collapsed };
        mark.Children.Add(new System.Windows.Shapes.Ellipse { Fill = UI.Brush("#E6000000") });
        mark.Children.Add(new TextBlock { Text = "", FontFamily = Symbols, FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        tile.Child = mark;
        tile.MouseLeftButtonUp += (_, _) => click();
        return tile;
    }

    private static void Show(Border tile, ImageSource image) => tile.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };

    private static async Task<ImageSource?> Decode(byte[] bytes)
        => await Task.Run(() =>
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit(); image.StreamSource = new MemoryStream(bytes); image.DecodePixelWidth = (int)(WallTileWidth * 2); image.CacheOption = BitmapCacheOption.OnLoad; image.EndInit(); image.Freeze();
                return (ImageSource?)image;
            }
            catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException) { return null; }
        });

    private void FillCollection(WrapPanel tiles, ScrollViewer scroll, DockWallpapers.WallState state, PanelLook look, CancellationToken token, Action<string> say)
    {
        bool loading = false;
        void Add(IEnumerable<CommonsPicture> pictures)
        {
            foreach (var picture in pictures)
            {
                var p = picture;
                var tile = WallTile(p.Title == state.Current, $"{(p.Author.Length > 0 ? p.Author : "?")} · Pixabay · {p.Width}×{p.Height}", () => SetWallpaper(p, null, say));
                tiles.Children.Add(tile);
                _ = LoadThumb(p.ThumbUrl, () => DockWallpapers.BytesAsync(p.ThumbUrl, token), tile, token);
            }
        }
        async void More(bool first)
        {
            if (loading) return;
            loading = true;
            try { Add(await DockWallpapers.PageAsync(first, token)); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException) { if (!token.IsCancellationRequested) say(ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.BadRequest } ? Loc.T("API 密钥无效。", "The API key was not accepted.") : Loc.T("无法连接 Pixabay。", "Could not reach Pixabay.")); }
            finally { loading = false; }
        }
        if (DockWallpapers.Listed.Count > 0) Add(DockWallpapers.Listed); else More(true);
        scroll.ScrollChanged += (_, e) => { if (e.VerticalChange != 0 && scroll.VerticalOffset >= scroll.ScrollableHeight - 60) More(false); };
    }

    private void FillFolder(WrapPanel tiles, DockWallpapers.WallState state, PanelLook look, CancellationToken token)
    {
        var files = DockWallpapers.FolderPictures(state.Folder);
        if (files.Count == 0)
        {
            tiles.Children.Add(UI.Centered(state.Folder.Length == 0 ? Loc.T("选择一个有图片的文件夹。", "Choose a folder with pictures.") : Loc.T("这个文件夹里没有图片。", "No pictures in this folder."), 13, look.Tertiary).Also(t => t.Margin = new Thickness(4, 14, 0, 0)));
            return;
        }
        foreach (var file in files)
        {
            var f = file;
            var tile = WallTile(string.Equals(f, state.Current, StringComparison.OrdinalIgnoreCase), Path.GetFileName(f), () => SetWallpaper(null, f, _ => { }));
            tiles.Children.Add(tile);
            _ = LoadThumb(f, () => File.ReadAllBytesAsync(f, token), tile, token);
        }
    }

    private static async Task LoadThumb(string key, Func<Task<byte[]>> bytes, Border tile, CancellationToken token)
    {
        try
        {
            if (!WallThumbs.TryGetValue(key, out var image))
            {
                if (await Decode(await bytes()) is not { } decoded) return;
                WallThumbs[key] = image = decoded;
            }
            if (!token.IsCancellationRequested) Show(tile, image);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException) { }
    }

    private static async void SetWallpaper(CommonsPicture? picture, string? path, Action<string> say)
    {
        if (_wallBusy) return;
        _wallBusy = true;
        say(Loc.T("正在设置…", "Setting…"));
        try { say(await DockWallpapers.SetAsync(picture, path) is null ? Loc.T("无法设置这张图片。", "Could not set this picture.") : ""); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or System.Text.Json.JsonException or KeyNotFoundException) { say(Loc.T("无法下载这张图片。", "Could not download this picture.")); }
        finally { _wallBusy = false; }
    }
}
