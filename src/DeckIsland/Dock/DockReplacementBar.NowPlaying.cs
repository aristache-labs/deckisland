using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using MediaState = DeckIsland.Core.MediaState;

namespace DeckIsland;

// The panel the song title opens over the bar, after Crest's Now Playing card: "Now Playing" with the background switch; the cover, the
// title over the artist and the equalizer; the progress with its times; and the player, the transport and the volume. The look follows
// Settings › Music (the progress style, the background, the player's volume, the equalizer's bars), read again each second. The cover's
// colours fill the whole panel (DockBarPanel's underlay). The icons, cover, accent and progress are the island's own (MusicVisuals,
// MusicProgress); the progress only shows, it does not seek.
internal sealed partial class DockReplacementBar
{
    private const double PlayerWidth = 440, PlayerHeight = 170;

    private void ToggleNowPlaying(FrameworkElement from)
    {
        var backdrop = new MusicBackdrop();
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("nowplaying", from, (PlayerWidth + chrome, PlayerHeight + chrome), () => NowPlayingView(backdrop), focus: from.IsKeyboardFocused, underlay: backdrop);
    }

    private DeckSettings PlayerSettings => Host.Deck!.PanelSettings;
    private string PlayerKey() => $"{PlayerSettings.MusicProgressLook}|{PlayerSettings.MusicBackground}|{PlayerSettings.MusicPlayerVolume}|{PlayerSettings.MusicEqualizerBars}";

    private FrameworkElement NowPlayingView(MusicBackdrop backdrop)
    {
        var look = PanelTheme.Main;
        var host = new ContentControl { Height = PlayerHeight, IsTabStop = false };
        var tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        var frames = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(1d / 30) };
        Action? update = null;
        MusicEqualizer? equalizer = null;
        string built = "";
        double[] levels = new double[4];
        void Build()
        {
            built = PlayerKey();
            (host.Content, update, equalizer) = PlayerBody(look);
            var track = Host.Media?.Current;
            bool colours = track is not null && PlayerSettings.MusicBackground == MusicCardBackground.AlbumColours;
            if (colours) backdrop.SetColors(MusicBackdrop.Palette(Host.Media?.Cover as BitmapSource));
            backdrop.Visibility = colours ? Visibility.Visible : Visibility.Collapsed;
        }
        tick.Tick += (_, _) => { if (built != PlayerKey()) Build(); else update?.Invoke(); };
        frames.Tick += (_, _) =>
        {
            if (equalizer is null) return;
            var media = Host.Media;
            bool playing = media?.Current?.State == MediaState.Playing;
            if (media is not null && media.FlowLevels(levels, EqualizerMode.Flow)) equalizer.Show(levels, playing); else equalizer.Tick(media?.Peak() ?? 0, playing);
        };
        void Changed() => host.Dispatcher.BeginInvoke(Build, DispatcherPriority.Background);
        host.Loaded += (_, _) =>
        {
            Host.MediaChanged += Changed; Host.PresentMedia(host, true, false);
            tick.Start(); if (!ReducedMotion) frames.Start();
        };
        host.Unloaded += (_, _) => { Host.MediaChanged -= Changed; Host.PresentMedia(host, false, false); tick.Stop(); frames.Stop(); };
        Build();
        return host;
    }

    private static Color ColorOf(Brush brush) => brush is SolidColorBrush solid ? solid.Color : Colors.White;

    private (FrameworkElement, Action?, MusicEqualizer?) PlayerBody(PanelLook look)
    {
        var settings = PlayerSettings;
        var track = Host.Media?.Current;
        var art = Host.Media?.Cover as BitmapSource;
        var accent = MusicVisuals.Accent(art, look);
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        void Place(FrameworkElement element, int row) { Grid.SetRow(element, row); root.Children.Add(element); }

        // "Now Playing" and the background switch.
        var heading = UI.Centered(Loc.T("正在播放", "Now Playing"), 15, look.Primary, FontWeights.SemiBold);
        heading.HorizontalAlignment = HorizontalAlignment.Left;
        Place(heading, 0);
        if (track is null)
        {
            var empty = UI.Centered(Loc.T("没有正在播放的媒体", "Nothing is playing"), 14, look.Secondary);
            Grid.SetRowSpan(empty, 3); Place(empty, 1);
            return (root, null, null);
        }
        var palette = BackgroundSwitch(settings, look);
        palette.HorizontalAlignment = HorizontalAlignment.Right;
        Place(palette, 0);

        // The cover, the title over the artist, the equalizer.
        var song = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        song.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        song.ColumnDefinitions.Add(new ColumnDefinition());
        song.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var cover = MusicVisuals.Cover(art, 52, 10, outlined: true, look: look);
        cover.Margin = new Thickness(0, 0, 14, 0);
        song.Children.Add(cover);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = UI.Centered(track.Title, 15, look.Primary, FontWeights.SemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Left; title.TextTrimming = TextTrimming.CharacterEllipsis;
        var artist = UI.Centered(string.Join(" · ", new[] { track.Artist, track.Album }.Where(x => !string.IsNullOrEmpty(x))), 12.5, look.Secondary);
        artist.HorizontalAlignment = HorizontalAlignment.Left; artist.TextTrimming = TextTrimming.CharacterEllipsis; artist.Margin = new Thickness(0, 2, 0, 0);
        titles.Children.Add(title); titles.Children.Add(artist);
        Grid.SetColumn(titles, 1); song.Children.Add(titles);
        var equalizer = new MusicEqualizer
        {
            Bars = Math.Max(1, settings.MusicEqualizerBars), BarWidth = 2.5, Width = 18, Height = 14, Color = accent,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 2, 0),
        };
        Grid.SetColumn(equalizer, 2); song.Children.Add(equalizer);
        Place(song, 1);

        // The progress, in the style the settings choose, between its times.
        Action? update = null;
        if (track.HasTimeline)
        {
            var slider = new Slider { Minimum = 0, Maximum = Math.Max(1, track.Duration.TotalSeconds) };
            var progress = new Grid { Margin = new Thickness(0, 12, 0, 0), Height = 20 };
            progress.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            progress.ColumnDefinitions.Add(new ColumnDefinition());
            progress.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            var elapsed = UI.Centered("", 11, look.Tertiary); elapsed.HorizontalAlignment = HorizontalAlignment.Left;
            var remaining = UI.Centered("", 11, look.Tertiary); remaining.HorizontalAlignment = HorizontalAlignment.Right;
            foreach (var time in new[] { elapsed, remaining }) time.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
            var bar = new MusicProgress(slider, settings.MusicProgressLook, ColorOf(accent), ColorOf(UI.Brush(look.Hex("track"))), track.State == MediaState.Playing, track.SongKey);
            // A press and drag on the bar moves the song; the player takes the new place when the button is released.
            var grab = new Border { Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, IsEnabled = track.CanSeek };
            bool seeking = false; long holdUntil = 0; double fraction = 0;
            void Preview(System.Windows.Input.MouseEventArgs e)
            {
                fraction = Math.Clamp(e.GetPosition(grab).X / Math.Max(1, grab.ActualWidth), 0, 1);
                slider.Value = fraction * slider.Maximum;
                var position = TimeSpan.FromSeconds(slider.Value);
                elapsed.Text = Clock(position); remaining.Text = "-" + Clock(track.Duration - position);
            }
            grab.MouseLeftButtonDown += (_, e) => { seeking = true; grab.CaptureMouse(); Preview(e); e.Handled = true; };
            grab.MouseMove += (_, e) => { if (seeking) Preview(e); };
            grab.MouseLeftButtonUp += async (_, e) =>
            {
                if (!seeking) return;
                seeking = false; grab.ReleaseMouseCapture(); Preview(e);
                holdUntil = Environment.TickCount64 + 1500;
                if (Host.Media is { } player) await player.SeekAsync(track, fraction);
            };
            grab.LostMouseCapture += (_, _) => seeking = false;
            Grid.SetColumn(bar, 1); Grid.SetColumn(grab, 1); Grid.SetColumn(remaining, 2);
            progress.Children.Add(elapsed); progress.Children.Add(bar); progress.Children.Add(remaining); progress.Children.Add(grab);
            Place(progress, 2);
            update = () =>
            {
                if (seeking || Environment.TickCount64 < holdUntil) return;
                var now = Host.Media?.Current;
                if (now is null || !now.HasTimeline) return;
                var position = now.Position(DateTimeOffset.Now);
                slider.Value = Math.Clamp(position.TotalSeconds, 0, slider.Maximum);
                elapsed.Text = Clock(position); remaining.Text = "-" + Clock(now.Duration - position);
            };
            update();
        }

        // The player (its list of sources) at the left, the transport in the middle, the volume, the pin and the fold at the right.
        var bottom = new Grid { VerticalAlignment = VerticalAlignment.Bottom };
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition());
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        if (track.Source.Length > 0) bottom.Children.Add(SourceButton(track, look));
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        var media = Host.Media;
        string On(bool on) => on ? look.Primary : look.Tertiary;
        var modes = MusicPlaybackModes.Supported(track);
        if (track.SeparateModes)
            controls.Children.Add(PlayerKey("shuffle", 15, track.CanShuffle, UI.Brush(On(track.Shuffle)), () => media?.CommandAsync(track.Id, MediaCommand.Shuffle), look));
        else if (modes.Count > 0)
        {
            var mode = MusicPlaybackModes.Current(track);
            controls.Children.Add(PlayerKey(mode == MusicPlaybackMode.Shuffle ? "shuffle" : mode == MusicPlaybackMode.Order ? "sequential" : "repeat", 15, true, UI.Brush(look.Secondary),
                async () => { if (media is not null) { await media.SetPlaybackModeAsync(track.Id, MusicPlaybackModes.Next(track)); await media.RefreshAsync(); } }, look));
        }
        controls.Children.Add(PlayerKey("previous", 16, track.CanPrevious, UI.Brush(look.Primary), () => media?.CommandAsync(track.Id, MediaCommand.Previous), look));
        controls.Children.Add(PlayerKey(track.State == MediaState.Playing ? "pause" : "play", 22, true, UI.Brush(look.Primary), () => media?.CommandAsync(track.Id, MediaCommand.PlayPause), look));
        controls.Children.Add(PlayerKey("next", 16, track.CanNext, UI.Brush(look.Primary), () => media?.CommandAsync(track.Id, MediaCommand.Next), look));
        if (track.SeparateModes)
            controls.Children.Add(PlayerKey("repeat", 15, track.CanRepeat, UI.Brush(On(track.Repeat != MediaRepeat.None)), () => media?.CommandAsync(track.Id, MediaCommand.Repeat), look));
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(controls, 1); bottom.Children.Add(controls);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        if (settings.MusicPlayerVolume && track.Source.Length > 0)
        {
            string source = track.Source;
            var volume = new MusicVolumeBar(ColorOf(accent), ColorOf(UI.Brush(look.Hex("track"))), ColorOf(UI.Brush(look.Secondary)))
                { VerticalAlignment = VerticalAlignment.Center, Width = 56, Margin = new Thickness(0, 0, 4, 0) };
            float? level = PlayerVolume.Read(source);
            volume.Available = level is not null; volume.Level = level ?? 0;
            volume.Changed += value => PlayerVolume.Set(source, (float)value);
            tools.Children.Add(volume);
            var refresh = update;
            update = () => { refresh?.Invoke(); if (PlayerVolume.Read(source) is { } now) { volume.Available = true; volume.Level = now; } };
        }
        bool pinned = media?.Pinned == track.Id;
        tools.Children.Add(SmallKey(PinIcon(UI.Brush(pinned ? look.Primary : look.Tertiary)), pinned ? Loc.T("取消固定此来源", "Unpin this player") : Loc.T("固定此来源", "Pin this player"),
            () => media?.Pin(pinned ? null : track.Id)));
        tools.Children.Add(SmallKey(new TextBlock { Text = "\uE70D", FontFamily = Symbols, FontSize = 11, Foreground = UI.Brush(look.Tertiary) }, Loc.T("收起", "Close"), () => Panel.Close()));
        Grid.SetColumn(tools, 2); bottom.Children.Add(tools);
        Place(bottom, 3);
        return (root, update, equalizer);
    }

    // The round picture button at the card's corner: the cover's colours behind the card, or the plain surface.
    private FrameworkElement BackgroundSwitch(DeckSettings settings, PanelLook look)
    {
        bool colours = settings.MusicBackground == MusicCardBackground.AlbumColours;
        var glyph = new TextBlock
        {
            Text = "", FontFamily = Symbols, FontSize = 13, Foreground = UI.Brush(colours ? look.Primary : look.Secondary),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var face = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = colours ? UI.Brush("#26FFFFFF") : Brushes.Transparent, Child = glyph };
        var button = new Button
        {
            Content = face, Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, Template = PlayerKeyTemplate(),
            ToolTip = colours ? Loc.T("背景：专辑配色（点击切换为纯色）", "Background: album colours (click for plain)") : Loc.T("背景：纯色（点击切换为专辑配色）", "Background: plain (click for album colours)"),
        };
        System.Windows.Automation.AutomationProperties.SetName(button, Loc.T("切换卡片背景", "Switch the card's background"));
        button.Click += (_, _) =>
        {
            var edited = PlayerSettings.Copy();
            edited.MusicBackground = colours ? MusicCardBackground.Plain : MusicCardBackground.AlbumColours;
            Host.UpdateSettingsFor(Host.Deck!.Profile, edited);
        };
        return button;
    }

    // The player's name with a chevron: a menu of the players that play, one of which is kept (pinned).
    private FrameworkElement SourceButton(MediaTrack track, PanelLook look)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var name = UI.Centered(track.Source, 12, look.Tertiary); name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxWidth = 64;
        row.Children.Add(name);
        row.Children.Add(new TextBlock { Text = "\uE70E", FontFamily = Symbols, FontSize = 9, Foreground = UI.Brush(look.Tertiary), Margin = new Thickness(4, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var button = new Button
        {
            Content = row, HorizontalAlignment = HorizontalAlignment.Left, Height = 28, Padding = new Thickness(0), Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, Template = PlayerKeyTemplate(),
        };
        System.Windows.Automation.AutomationProperties.SetName(button, Loc.T("播放来源", "Player"));
        button.Click += (_, _) =>
        {
            if (Host.Media is not { } media) return;
            var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
            foreach (var other in media.Tracks)
            {
                var item = new MenuItem { Header = string.IsNullOrEmpty(other.Source) ? other.Title : other.Source, IsChecked = other.Id == track.Id, IsCheckable = false };
                item.Click += (_, _) => media.Pin(other.Id);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        return button;
    }

    private static FrameworkElement PinIcon(Brush ink)
    {
        var canvas = new Canvas { Width = 16, Height = 16 };
        canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M9.6,1.6 L14.4,6.4 L12.2,7.3 L9.3,10.2 L9.7,12.8 L8.4,14.1 L1.9,7.6 L3.2,6.3 L5.8,6.7 L8.7,3.8 Z"), Fill = ink, Stroke = ink, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round });
        canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M5.1,10.9 L1.6,14.4"), Stroke = ink, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        return new Viewbox { Width = 13, Height = 13, Child = canvas };
    }

    private FrameworkElement SmallKey(UIElement icon, string name, Action click)
    {
        var button = new Button
        {
            Content = icon, Width = 26, Height = 28, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand, Template = PlayerKeyTemplate(), ToolTip = name,
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private FrameworkElement PlayerKey(string icon, double size, bool enabled, Brush ink, Func<Task?> command, PanelLook look)
    {
        var button = new Button
        {
            Content = MusicVisuals.Icon(icon, size, ink, look), Width = 40, Height = 34, Margin = new Thickness(4, 0, 4, 0), Padding = new Thickness(0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), IsEnabled = enabled, Opacity = enabled ? 1 : 0.35, Cursor = System.Windows.Input.Cursors.Hand,
            Template = PlayerKeyTemplate(),
        };
        System.Windows.Automation.AutomationProperties.SetName(button, icon);
        button.Click += async (_, _) => { if (command() is { } task) await task; };
        return button;
    }

    private static ControlTemplate PlayerKeyTemplate()
    {
        var layer = new FrameworkElementFactory(typeof(Border));
        layer.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        layer.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        layer.AppendChild(presenter);
        return new ControlTemplate(typeof(Button)) { VisualTree = layer };
    }

    private static string Clock(TimeSpan time)
    {
        if (time < TimeSpan.Zero) time = TimeSpan.Zero;
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
    }
}
