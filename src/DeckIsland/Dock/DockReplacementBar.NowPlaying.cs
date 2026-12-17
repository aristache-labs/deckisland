using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using MediaState = DeckIsland.Core.MediaState;

namespace DeckIsland;

// The panel the song title opens over the bar: the island's Now Playing page (MainWindow.Music.cs) in the bar's panel, with its look:
// the cover, the title over the artist, the equalizer, the progress with its times, and shuffle, previous, play, next and repeat.
// The icons, cover and accent are the island's own (MusicVisuals); the seek bar is read-only here.
internal sealed partial class DockReplacementBar
{
    private const double PlayerWidth = 400, PlayerHeight = 246;

    private void ToggleNowPlaying(FrameworkElement from) =>
        Panel.Toggle("nowplaying", from, (PlayerWidth + 2 * DockReplacementPanels.Pad + 2, PlayerHeight + 2 * DockReplacementPanels.Pad + 2), NowPlayingView, focus: from.IsKeyboardFocused);

    // What the settings choose for the card (Settings › Music): the panel is built again when it changes.
    private DeckSettings PlayerSettings => Host.Deck!.PanelSettings;
    private string PlayerKey() => $"{PlayerSettings.MusicProgressLook}|{PlayerSettings.MusicBackground}|{PlayerSettings.MusicPlayerVolume}";

    private FrameworkElement NowPlayingView()
    {
        var look = PanelTheme.Main;
        var host = new ContentControl { Height = PlayerHeight, IsTabStop = false };
        var tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        var frames = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(1d / 30) };
        Action? update = null;
        MusicEqualizer? equalizer = null;
        string built = "";
        double[] levels = new double[4];
        void Build() { built = PlayerKey(); (host.Content, update, equalizer) = PlayerBody(look); }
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
        var layers = new Grid();
        // The card's background: the cover's colours in soft streaks, over the whole panel, or the plain surface.
        if (track is not null && settings.MusicBackground == MusicCardBackground.AlbumColours)
        {
            var backdrop = new MusicBackdrop { IsHitTestVisible = false, Margin = new Thickness(-DockReplacementPanels.Pad - 1) };
            backdrop.SetColors(MusicBackdrop.Palette(art));
            layers.Children.Add(backdrop);
        }
        var root = new Grid();
        layers.Children.Add(root);
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = UI.Centered(Loc.T("正在播放", "Now Playing"), 14, look.Primary, FontWeights.SemiBold);
        heading.HorizontalAlignment = HorizontalAlignment.Left;
        root.Children.Add(heading);
        if (track is null)
        {
            var empty = UI.Centered(Loc.T("没有正在播放的媒体", "Nothing is playing"), 14, look.Secondary);
            Grid.SetRow(empty, 2); root.Children.Add(empty);
            return (layers, null, null);
        }
        root.Children.Add(BackgroundSwitch(settings, look));

        // Cover, titles, equalizer.
        var top = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var cover = MusicVisuals.Cover(art, 64, 12, outlined: true, look: look);
        cover.Margin = new Thickness(0, 0, 14, 0);
        top.Children.Add(cover);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = UI.Centered(track.Title, 16, look.Primary, FontWeights.SemiBold); title.HorizontalAlignment = HorizontalAlignment.Left; title.TextTrimming = TextTrimming.CharacterEllipsis;
        string artist = string.Join(" · ", new[] { track.Artist, track.Album }.Where(x => !string.IsNullOrEmpty(x)));
        var line = UI.Centered(artist, 13, look.Secondary); line.HorizontalAlignment = HorizontalAlignment.Left; line.TextTrimming = TextTrimming.CharacterEllipsis;
        titles.Children.Add(title); titles.Children.Add(line);
        Grid.SetColumn(titles, 1); top.Children.Add(titles);
        var eq = new MusicEqualizer { Bars = settings.MusicEqualizerBars, BarWidth = 3, Width = 18, Height = 16, Color = accent, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 4, 0, 0) };
        Grid.SetColumn(eq, 2); top.Children.Add(eq);
        Grid.SetRow(top, 1); root.Children.Add(top);

        var lower = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        Grid.SetRow(lower, 2); root.Children.Add(lower);

        // Progress, in the style the settings choose, with its times.
        Action? update = null;
        if (track.HasTimeline)
        {
            var slider = new Slider { Minimum = 0, Maximum = Math.Max(1, track.Duration.TotalSeconds) };
            var progress = new Grid { Margin = new Thickness(0, 12, 0, 0), Height = 26 };
            progress.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            progress.ColumnDefinitions.Add(new ColumnDefinition());
            progress.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            var elapsed = UI.Centered("", 11, look.Secondary); elapsed.HorizontalAlignment = HorizontalAlignment.Left;
            var remaining = UI.Centered("", 11, look.Secondary); remaining.HorizontalAlignment = HorizontalAlignment.Right;
            var bar = new MusicProgress(slider, settings.MusicProgressLook, ColorOf(accent), ColorOf(UI.Brush(look.Hex("track"))), track.State == MediaState.Playing, track.SongKey) { VerticalAlignment = VerticalAlignment.Stretch };
            Grid.SetColumn(bar, 1); Grid.SetColumn(remaining, 2);
            progress.Children.Add(elapsed); progress.Children.Add(bar); progress.Children.Add(remaining);
            lower.Children.Add(progress);
            update = () =>
            {
                var now = Host.Media?.Current;
                if (now is null || !now.HasTimeline) return;
                var position = now.Position(DateTimeOffset.Now);
                slider.Value = Math.Clamp(position.TotalSeconds, 0, slider.Maximum);
                elapsed.Text = Clock(position); remaining.Text = "-" + Clock(now.Duration - position);
            };
            update();
        }

        // Transport: the playback modes as the island has them, left and right of previous, play and next.
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        var media = Host.Media;
        string On(bool on) => on ? look.Primary : look.Tertiary;
        var modes = MusicPlaybackModes.Supported(track);
        if (track.SeparateModes)
            controls.Children.Add(PlayerKey("shuffle", 16, track.CanShuffle, UI.Brush(On(track.Shuffle)), () => media?.CommandAsync(track.Id, MediaCommand.Shuffle), look));
        else if (modes.Count > 0)
        {
            var mode = MusicPlaybackModes.Current(track);
            controls.Children.Add(PlayerKey(mode == MusicPlaybackMode.Shuffle ? "shuffle" : mode == MusicPlaybackMode.Order ? "sequential" : "repeat", 16, true, UI.Brush(look.Secondary),
                async () => { if (media is not null) { await media.SetPlaybackModeAsync(track.Id, MusicPlaybackModes.Next(track)); await media.RefreshAsync(); } }, look));
        }
        controls.Children.Add(PlayerKey("previous", 18, track.CanPrevious, UI.Brush(look.Primary), () => media?.CommandAsync(track.Id, MediaCommand.Previous), look));
        controls.Children.Add(PlayerKey(track.State == MediaState.Playing ? "pause" : "play", 28, true, UI.Brush(look.Primary), () => media?.CommandAsync(track.Id, MediaCommand.PlayPause), look));
        controls.Children.Add(PlayerKey("next", 18, track.CanNext, UI.Brush(look.Primary), () => media?.CommandAsync(track.Id, MediaCommand.Next), look));
        if (track.SeparateModes)
            controls.Children.Add(PlayerKey("repeat", 16, track.CanRepeat, UI.Brush(On(track.Repeat != MediaRepeat.None)), () => media?.CommandAsync(track.Id, MediaCommand.Repeat), look));
        lower.Children.Add(controls);

        // The player's own volume, as on the card.
        if (settings.MusicPlayerVolume && track.Source.Length > 0)
        {
            string source = track.Source;
            var volume = new MusicVolumeBar(ColorOf(accent), ColorOf(UI.Brush(look.Hex("track"))), ColorOf(UI.Brush(look.Primary)))
                { HorizontalAlignment = HorizontalAlignment.Center, Width = 150, Margin = new Thickness(0, 2, 0, 0) };
            float? level = PlayerVolume.Read(source);
            volume.Available = level is not null; volume.Level = level ?? 0;
            volume.Changed += value => PlayerVolume.Set(source, (float)value);
            lower.Children.Add(volume);
            var refresh = update;
            update = () => { refresh?.Invoke(); if (PlayerVolume.Read(source) is { } now) { volume.Available = true; volume.Level = now; } };
        }
        return (layers, update, eq);
    }

    // The palette button at the card's corner: the cover's colours behind the card, or the plain surface.
    private FrameworkElement BackgroundSwitch(DeckSettings settings, PanelLook look)
    {
        bool colours = settings.MusicBackground == MusicCardBackground.AlbumColours;
        var button = new Button
        {
            Content = new TextBlock { Text = "\uE790", FontFamily = Symbols, FontSize = 14, Foreground = UI.Brush(colours ? look.Primary : look.Secondary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            Width = 26, Height = 26, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(0),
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

    private FrameworkElement PlayerKey(string icon, double size, bool enabled, Brush ink, Func<Task?> command, PanelLook look)
    {
        var button = new Button
        {
            Content = MusicVisuals.Icon(icon, size, ink, look), Width = 44, Height = 36, Margin = new Thickness(4, 0, 4, 0), Padding = new Thickness(0),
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
        layer.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)) is var presenter ? Centered(presenter) : presenter);
        return new ControlTemplate(typeof(Button)) { VisualTree = layer };
    }

    private static FrameworkElementFactory Centered(FrameworkElementFactory presenter)
    {
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        return presenter;
    }

    private static string Clock(TimeSpan time)
    {
        if (time < TimeSpan.Zero) time = TimeSpan.Zero;
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
    }
}
