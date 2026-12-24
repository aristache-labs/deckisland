using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// The rain map of a place, on the island's weather page and in the taskbar's weather panel: its head (back, the distances), the map in
// grey with the rain over it, and the hours with a play button. Made when the button is pressed, and the same one is put into the page
// each time the page is drawn again, so the hour and the distance stay. Nothing is asked for before it is on screen.
internal sealed class RainMapView : Grid
{
    // A radar: rings and a sweep, in 24 units; and the two keys of the player.
    public const string Icon = "M12 3a9 9 0 1 0 9 9M12 7.5a4.5 4.5 0 1 0 4.5 4.5M12 12l6.5-6.5M12 12h.01";
    private const string BackIcon = "M15 5l-7 7 7 7", PlayIcon = "M7 5l11 7-11 7z", PauseIcon = "M8 5v14M16 5v14";
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(700);
    // Kept while DeckIsland runs.
    private static int _km = RainMap.Distances[1];

    private readonly PanelLook _look;
    private readonly WeatherPoint _place;
    private readonly string? _server;
    private readonly Action _back;
    private readonly bool _dark;
    private readonly Border _distances = new();
    private readonly Canvas _map = new() { ClipToBounds = true };
    private readonly Canvas _tiles = new();
    private readonly Image _rain = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly FrameworkElement _mark;
    private readonly TextBlock _state, _figure, _hour;
    private readonly Slider _slider = new() { Minimum = 0, IsMoveToPointEnabled = true, IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 1, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _play = new();
    private readonly DispatcherTimer _playing = new() { Interval = Step };
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private CancellationTokenSource? _request;
    private RainField? _field;
    private int[] _hours = [];
    private bool _mapMissing;
    private string _drawnMap = "";

    /// <summary>The clock; the renderer gives it a fixed time.</summary>
    internal Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.Now;

    public RainMapView(PanelLook look, WeatherPoint place, string? tileServer, Action back)
    {
        _look = look; _place = place; _server = tileServer; _back = back;
        var ink = (Color)ColorConverter.ConvertFromString(look.Primary);
        _dark = ink.R + ink.G + ink.B > 382;
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });

        Children.Add(Head());

        _mark = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = UI.Brush(look.Accent), Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
        _map.Children.Add(_tiles); _map.Children.Add(_rain); _map.Children.Add(_mark);
        _state = AgendaDraw.Words("", 12.5, 18, look.Secondary, wrap: true);
        _state.HorizontalAlignment = HorizontalAlignment.Center; _state.VerticalAlignment = VerticalAlignment.Center; _state.TextAlignment = TextAlignment.Center; _state.MaxWidth = 320;
        // Above the place's mark, which stands in the middle.
        _state.Margin = new Thickness(0, 0, 0, 56);
        var frame = new Border { CornerRadius = new CornerRadius(8), Background = UI.Brush(look.Fill), Margin = new Thickness(0, 8, 0, 4), Child = new Grid { Children = { _map, _state, Legend(), Credit() } } };
        frame.SizeChanged += (_, e) =>
        {
            frame.Child.Clip = new RectangleGeometry(new Rect(e.NewSize), 8, 8);
            Place(); _settle.Stop(); _settle.Start();
        };
        SetRow(frame, 1); Children.Add(frame);

        var foot = new DockPanel { LastChildFill = true };
        _play.VerticalAlignment = VerticalAlignment.Center; _play.Margin = new Thickness(-4, 0, 6, 0);
        DockPanel.SetDock(_play, Dock.Left); foot.Children.Add(_play);
        _figure = AgendaDraw.Words("", 12.5, 18, look.Primary, FontWeights.SemiBold); _figure.VerticalAlignment = VerticalAlignment.Center; _figure.MinWidth = 78; _figure.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(_figure, Dock.Right); foot.Children.Add(_figure);
        _hour = AgendaDraw.Words("", 12, 18, look.Secondary); _hour.VerticalAlignment = VerticalAlignment.Center; _hour.MinWidth = 62; _hour.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(_hour, Dock.Right); foot.Children.Add(_hour);
        _slider.Template = DockReplacementBar.SliderTemplate(look.Accent, look.Track);
        AutomationProperties.SetName(_slider, Loc.T("小时", "Hour"));
        foot.Children.Add(_slider);
        SetRow(foot, 2); Children.Add(foot);

        _slider.ValueChanged += (_, _) => ShowHour();
        // Taken hold of: it stops playing.
        _slider.PreviewMouseDown += (_, _) => Play(false);
        _slider.PreviewKeyDown += (_, _) => Play(false);
        _playing.Tick += (_, _) => { if (IsVisible) _slider.Value = _slider.Value >= _slider.Maximum ? 0 : _slider.Value + 1; else Play(false); };
        _settle.Tick += (_, _) => { _settle.Stop(); if (IsVisible) DrawMap(); };
        // Put into a page drawn again it leaves and comes back at once: only one that stays away is let go, and reads the rain again when it is back.
        Loaded += (_, _) => { if (_request is null) Load(); };
        Unloaded += (_, _) => Dispatcher.BeginInvoke(() => { if (!IsLoaded) Stop(); }, DispatcherPriority.Background);
        PlayKey();
    }

    private void Stop() { Play(false); _settle.Stop(); _request?.Cancel(); _request = null; _drawnMap = ""; }

    /// <summary>Takes it out of the page it is in, to be put into another.</summary>
    public RainMapView Freed() { (Parent as Panel)?.Children.Remove(this); return this; }

    private FrameworkElement Head()
    {
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new DockPanel();
        var back = Key(BackIcon, Loc.T("返回", "Back"), _back); back.Margin = new Thickness(-6, 0, 4, 0);
        left.Children.Add(back);
        var title = AgendaDraw.Words(Loc.T("降雨地图", "Rain map"), 15, 22, _look.Primary, FontWeights.SemiBold); title.VerticalAlignment = VerticalAlignment.Center;
        left.Children.Add(title);
        var name = AgendaDraw.Words(City.BriefOf(_place.Name), 11.5, 18, _look.Tertiary); name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(8, 2, 8, 0);
        left.Children.Add(name);
        head.Children.Add(left);
        SetColumn(_distances, 1); head.Children.Add(_distances);
        Distances();
        return head;
    }

    private void Distances(int? from = null)
    {
        var buttons = RainMap.Distances.Select(km =>
        {
            bool on = km == _km;
            var words = AgendaDraw.Words($"{km} km", 12, 16, on ? _look.Primary : _look.Secondary); words.VerticalAlignment = VerticalAlignment.Center;
            return AgendaDraw.Segment(_look, words, Loc.T($"周围 {km} 公里", $"{km} km around"), on, () =>
            {
                if (_km == km) return;
                int was = Array.IndexOf(RainMap.Distances, _km);
                _km = km; Distances(was); Load();
            }, bright => words.Foreground = UI.Brush(bright ? _look.Primary : _look.Secondary), 20, new Thickness(9, 0, 9, 0));
        }).ToList();
        _distances.Child = AgendaDraw.Segments(_look, buttons, Array.IndexOf(RainMap.Distances, _km), from, !DockReplacementBar.ReducedMotion);
    }

    private Button Key(string icon, string name, Action click)
    {
        var face = new Grid { Width = 24, Children = { AgendaDraw.Icon(icon, 15, _look.Secondary, 2) } };
        var button = AgendaDraw.Face(_look, face, name, click, 22, 6, new Thickness(0));
        button.ToolTip = name;
        return button;
    }

    private void PlayKey() => _play.Child = Key(_playing.IsEnabled ? PauseIcon : PlayIcon, _playing.IsEnabled ? Loc.T("暂停", "Pause") : Loc.T("播放", "Play"), () => Play(!_playing.IsEnabled));

    private void Play(bool on)
    {
        if (on == _playing.IsEnabled || on && _hours.Length < 2) return;
        _playing.IsEnabled = on;
        PlayKey();
    }

    // The colours and what they stand for, over the map's lower left.
    private FrameworkElement Legend()
    {
        var bar = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (int i = 0; i < RainMap.Scale.Length; i++) bar.GradientStops.Add(new GradientStop(Color.FromRgb(RainMap.Scale[i].R, RainMap.Scale[i].G, RainMap.Scale[i].B), (double)i / (RainMap.Scale.Length - 1)));
        TextBlock Small(string text) { var words = AgendaDraw.Words(text, 10, 14, _look.Primary); words.VerticalAlignment = VerticalAlignment.Center; return words; }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { Small("0.1"), new Border { Width = 64, Height = 6, CornerRadius = new CornerRadius(3), Background = bar, Margin = new Thickness(5, 0, 5, 0) }, Small("20 mm/h") } };
        return Plate(row, HorizontalAlignment.Left);
    }

    // Always on the map, as OpenStreetMap's licence asks.
    private FrameworkElement Credit() => Plate(UI.Link("© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright", 10, 14), HorizontalAlignment.Right);

    private Border Plate(UIElement content, HorizontalAlignment side) => new()
    {
        Child = content, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(6), CornerRadius = new CornerRadius(5), HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Bottom,
        Background = new SolidColorBrush(_dark ? Color.FromArgb(0xC8, 0x16, 0x16, 0x1A) : Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF)),
    };

    private async void Load()
    {
        Play(false);
        _request?.Cancel();
        var request = _request = new CancellationTokenSource();
        _field = null; _hours = []; _rain.Source = null; _figure.Text = _hour.Text = ""; _slider.IsEnabled = _play.IsEnabled = false;
        _state.Text = Loc.T("正在获取降雨…", "Getting the rain…");
        DrawMap();
        int km = _km;
        string? body = null;
        try { body = WeatherData.Offline ? null : await RainMap.FetchAsync(_place.Latitude, _place.Longitude, km, request.Token); }
        catch (OperationCanceledException) { return; }
        if (request.IsCancellationRequested) return;
        Present(body is null ? null : RainMap.Parse(body));
    }

    /// <summary>Shows this rain, or that there is none to be had.</summary>
    internal void Present(RainField? field)
    {
        _field = field;
        _hours = field is null ? [] : RainMap.Shown(field, Clock());
        if (_hours.Length == 0) { _state.Text = Loc.T("暂时无法获取降雨。", "The rain is not available right now."); return; }
        Told();
        _slider.Maximum = _hours.Length - 1; _slider.Value = 0;
        _slider.IsEnabled = true; _play.IsEnabled = _hours.Length > 1;
        ShowHour();
    }

    private void Told()
    {
        if (_field is not null) _state.Text = _mapMissing ? Loc.T("地图暂时无法加载，降雨仍然显示。", "The map could not be loaded. The rain is still shown.") : "";
    }

    private void ShowHour()
    {
        if (_field is not { } field || _hours.Length == 0) return;
        int hour = _hours[Math.Clamp((int)Math.Round(_slider.Value), 0, _hours.Length - 1)];
        _rain.Source = Drawn(field, hour);
        double here = RainMap.At(field, hour, .5, .5);
        _figure.Text = here < .05 ? Loc.T("无雨", "No rain") : here.ToString(here < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + " mm/h";
        _hour.Text = _slider.Value < .5 ? Loc.T("现在", "Now") : WeatherText.Clock(field.Ends[hour].AddHours(-1).DateTime);
        AutomationProperties.SetHelpText(_slider, $"{_hour.Text}, {_figure.Text}");
    }

    private static BitmapSource Drawn(RainField field, int hour)
    {
        const int width = 132, height = 60;
        var pixels = new byte[width * height * 4];
        for (int y = 0, at = 0; y < height; y++)
            for (int x = 0; x < width; x++, at += 4)
            {
                var (a, r, g, b) = RainMap.Color(RainMap.At(field, hour, x / (width - 1.0), y / (height - 1.0)));
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (b, g, r, a);
            }
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        picture.Freeze();
        return picture;
    }

    private double MapWidth => (_map.Parent as FrameworkElement)?.ActualWidth ?? 0;
    private double MapHeight => (_map.Parent as FrameworkElement)?.ActualHeight ?? 0;

    // The rain's area and the place's mark, in the middle of the map.
    private void Place()
    {
        double width = MapWidth, height = MapHeight;
        if (width <= 0 || height <= 0) return;
        double unit = RainMap.UnitsPerKm(width, height, _km), h = 2 * _km * unit, w = h * RainMap.Reach;
        (_rain.Width, _rain.Height) = (w, h);
        Canvas.SetLeft(_rain, (width - w) / 2); Canvas.SetTop(_rain, (height - h) / 2);
        Canvas.SetLeft(_mark, width / 2 - 5); Canvas.SetTop(_mark, height / 2 - 5);
    }

    private async void DrawMap()
    {
        double width = MapWidth, height = MapHeight;
        if (width <= 0 || height <= 0 || _request is not { } request) return;
        string key = $"{_km}|{width:0}|{height:0}";
        if (key == _drawnMap) return;
        _drawnMap = key;
        Place();
        _tiles.Children.Clear();
        _mapMissing = false;
        _tiles.Opacity = _dark ? .7 : .9;
        var tiles = RainMap.Tiles(_place.Latitude, _place.Longitude, _km, width, height).ToList();
        try
        {
            var shown = await Task.WhenAll(tiles.Select(async tile =>
            {
                var picture = await MapTiles.GetAsync(_server, tile, _dark, request.Token);
                if (picture is null || key != _drawnMap || request.IsCancellationRequested) return picture is not null;
                // A hair larger than its place, so no line shows between two.
                var image = new Image { Source = picture, Width = tile.Size + .6, Height = tile.Size + .6, Stretch = Stretch.Fill };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                Canvas.SetLeft(image, tile.Left); Canvas.SetTop(image, tile.Top);
                _tiles.Children.Add(image);
                return true;
            }));
            if (key != _drawnMap || request.IsCancellationRequested) return;
            _mapMissing = !shown.Contains(true);
            Told();
        }
        catch (OperationCanceledException) { }
    }
}
