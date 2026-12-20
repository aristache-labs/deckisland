using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using M = DeckIsland.Core.DockReplacementMedia;
using MediaState = DeckIsland.Core.MediaState;

namespace DeckIsland;

// The AI and media widgets (Step 26), after Crest's MediaFaces and Widget.tsx: AI usage (a ring per app), Song title (the scrolling
// line, or the play key, the cover with keys, the disc, the line with its progress), Equalizer and Microphone (alone, or with the
// sound). The song, the sound and the usage are DeckIsland's own (App.Media, MusicEqualizer, the panels' quota rings), read only while
// one of these is on a bar. The keys are drawn, not buttons: a click lands on the one under the pointer (DockReplacementMedia.WidgetKey).
internal sealed partial class DockReplacementBar
{
    private readonly Dictionary<string, FrameworkElement> _mediaFaces = [];
    private static bool IsMedia(string id) => id is "rings" or "title" or "equalizer" or "mic";

    private FrameworkElement MediaItem(string id)
    {
        var host = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        var face = new Border { Padding = new Thickness(8, 0, 8, 0), Height = Height, Child = host, Background = Brushes.Transparent };
        var button = PreviewButton(DockItemInfo.Name(id), face);
        _mediaFaces[id] = host;
        MusicEqualizer? equalizer = null;
        string drawnKey = "";
        FrameworkElement? root = null;
        void Draw()
        {
            var (body, words, key) = MediaFace(id);
            // The AI usage widget is hidden while no AI app has focus.
            if (id == "rings" && root is not null) root.Visibility = body is null ? Visibility.Collapsed : Visibility.Visible;
            // The same song in the same state keeps its face, so the title's scrolling is not started over at each tick.
            if (body is null || key != drawnKey || key.Length == 0)
            {
                drawnKey = key;
                host.Content = body ?? (id == "rings" ? null : new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = Symbols, FontSize = _icon * 0.75, Foreground = _ink, Opacity = DockReplacementWindowsButtons.Dim });
                equalizer = body as MusicEqualizer;
            }
            AutomationProperties.SetName(button, words is null ? DockItemInfo.Name(id) : $"{DockItemInfo.Name(id)}: {words}");
            button.ToolTip = words;
        }
        // The song and the microphone are told; the progress, the sound and the usage are read again each second; the equalizer
        // moves at 30 frames a second while a song plays.
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Draw();
        var frames = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(1d / 30) };
        double[] levels = new double[4];
        frames.Tick += (_, _) =>
        {
            if (equalizer is null) return;
            var media = Host.Media;
            bool playing = media?.Current?.State == MediaState.Playing;
            if (media is not null && media.FlowLevels(levels, EqualizerMode.Flow)) equalizer.Show(levels, playing);
            else equalizer.Tick(media?.Peak() ?? 0, playing);
        };
        void OnChange() => Dispatcher.BeginInvoke(Draw, DispatcherPriority.Background);
        button.Loaded += (_, _) =>
        {
            Host.MediaChanged += OnChange;
            Host.CallsChanged += OnChange;
            _hardwareShown.Add(id);
            Host.PresentBarWidgets(this, _hardwareShown);
            if (id == "equalizer") { Host.PresentMedia(this, true, false); if (!ReducedMotion) frames.Start(); }
            if (id != "equalizer") timer.Start();
            Draw();
        };
        button.Unloaded += (_, _) =>
        {
            Host.MediaChanged -= OnChange;
            Host.CallsChanged -= OnChange;
            timer.Stop(); frames.Stop();
            if (id == "equalizer") Host.PresentMedia(this, false, false);
            _hardwareShown.Remove(id);
            Host.PresentBarWidgets(this, _hardwareShown.Count > 0 ? _hardwareShown : null);
        };
        root = _tiles ? Surface(button, TileRadius()) : button;
        Draw();
        return root;
    }

    // The face, what it says to a screen reader, and a key that changes when the face must be drawn anew.
    private (FrameworkElement? Body, string? Words, string Key) MediaFace(string id) => id switch
    {
        "rings" => AgentQuotaFace(),
        "title" => TitleFace(),
        "equalizer" => TrackNow is { } t
            ? (new MusicEqualizer { Bars = 4, BarWidth = 3 * K, Width = 16 * K, Height = 12 * K, Color = AccentBrush(), VerticalAlignment = VerticalAlignment.Center },
                M.TrackCaption(t.Title, t.Artist), "eq")
            : (null, null, ""),
        "mic" => MicFace(Variant("mic") == "both"),
        _ => (null, null, ""),
    };

    private MediaTrack? TrackNow => _sample ? SampleTrack : Host.Media?.Current;
    private ImageSource? CoverNow => _sample ? null : Host.Media?.Cover;

    private Brush AccentBrush() { var b = new SolidColorBrush(AccentColor); b.Freeze(); return b; }

    // The AI usage widget's face is AgentQuotaFace (DockReplacementBar.AgentQuota.cs).

    // ---- Song title ----

    private bool? _playWas;

    private (FrameworkElement?, string?, string) TitleFace()
    {
        if (TrackNow is not { } track || string.IsNullOrWhiteSpace(track.Title) && string.IsNullOrWhiteSpace(track.Artist)) return (null, null, "");
        string v = Variant("title"), caption = M.TrackCaption(track.Title, track.Artist);
        bool playing = track.State == MediaState.Playing;
        // Lyrics on: the text version sings the line now while the song plays, as Crest's; the title otherwise.
        if (v == "text" && playing && !_sample && _settings.TitleLyrics && Host.Deck.DockLyric(track) is { Length: > 0 } sung) caption = sung;
        double? share = track.HasTimeline ? M.PlayedShare(track.Position(DateTimeOffset.Now), track.Duration) : null;
        string key = $"{v}|{caption}|{playing}|{CoverNow?.GetHashCode()}|{(v is "disc" or "track" ? Math.Round((share ?? 0) * 200) : 0)}";
        string words = playing ? caption : Loc.T($"{caption}，已暂停", $"{caption}, paused");
        var playGlyph = MediaGlyph(playing ? "" : "", 12 * K);
        if (_playWas is { } wasPlaying && wasPlaying != playing) Spring(playGlyph);
        _playWas = playing;
        switch (v)
        {
            case "play":
            {
                var row = Row(M.Gap * K);
                var disc = new Grid { Width = M.Disc * K, Height = M.Disc * K };
                disc.Children.Add(new Ellipse { Fill = _ink, Opacity = 0.14 });
                disc.Children.Add(playGlyph);
                row.Children.Add(disc);
                row.Children.Add(TwoLines(track, M.PlayText, playing));
                return (row, words, key);
            }
            case "cover":
            {
                var row = Row(0);
                var cover = new Border { Width = M.Cover * K, Height = M.Cover * K, CornerRadius = new CornerRadius(5 * K), ClipToBounds = true, Background = MediaFill(0.14) };
                cover.Child = CoverNow is { } art ? new Image { Source = art, Stretch = Stretch.UniformToFill } : MediaGlyph("", 10 * K, 0.5);
                row.Children.Add(cover);
                var lines = TwoLines(track, M.CoverText, playing);
                lines.Margin = new Thickness(M.Gap * K, 0, 0, 0);
                row.Children.Add(lines);
                foreach (var g in new[] { MediaGlyph("", 11 * K), MediaGlyph(playing ? "" : "", 14 * K), MediaGlyph("", 11 * K) })
                {
                    g.Width = M.Key * K; g.Margin = new Thickness(0);
                    row.Children.Add(g);
                }
                return (row, words, key);
            }
            case "disc":
            {
                double d = M.Key * K;
                var disc = new Grid { Width = d, Height = d };
                disc.Children.Add(new Ellipse { Stroke = _ink, StrokeThickness = 2 * K, Opacity = 0.25 });
                if (share > 0) disc.Children.Add(Arc(d, 2 * K, share.Value, _ink));
                disc.Children.Add(MediaGlyph(playing ? "" : "", 9 * K));
                return (disc, words, key);
            }
            case "track":
            {
                var row = Row(M.Gap * K);
                var column = new StackPanel { Width = M.TrackText * K, VerticalAlignment = VerticalAlignment.Center };
                column.Children.Add(Marquee(caption, M.TrackText, playing));
                var bar = Meter(share ?? 0, M.TrackText * K, 3 * K, _ink);
                bar.Margin = new Thickness(0, 4 * K, 0, 0);
                column.Children.Add(bar);
                row.Children.Add(column);
                var next = MediaGlyph("", 13 * K); next.Width = M.Key * K;
                row.Children.Add(next);
                return (row, words, key);
            }
            default:
                return (Marquee(caption, M.TitleMax, playing), words, key);
        }
    }

    private FrameworkElement Marquee(string text, double width, bool playing)
    {
        var marquee = new MusicMarquee { Text = text, FontSize = 12 * K, Foreground = _ink, CenterWhenFits = false, Width = width * K, Height = 16 * K, IsHitTestVisible = false, Laps = !_settings.TitleLoop };
        marquee.SetScrolling(playing && !ReducedMotion);
        return marquee;
    }

    // The title scrolling over the artist; without an artist the title alone.
    private FrameworkElement TwoLines(MediaTrack track, double width, bool playing)
    {
        var (top, bottom) = M.Lines(track.Title, track.Artist);
        var column = new StackPanel { Width = width * K, VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(Marquee(top, width, playing));
        if (bottom.Length > 0)
        {
            var artist = Small(bottom, 10.5, _ink, null, width * K);
            artist.Opacity = 0.6; artist.TextTrimming = TextTrimming.CharacterEllipsis; artist.HorizontalAlignment = HorizontalAlignment.Left;
            column.Children.Add(artist);
        }
        return column;
    }

    private Brush MediaFill(double opacity) { var b = _ink.CloneCurrentValue(); b.Opacity = opacity; b.Freeze(); return b; }

    private TextBlock MediaGlyph(string glyph, double size, double opacity = 1) => new()
    {
        Text = glyph, FontFamily = Symbols, FontSize = size, Foreground = _ink, Opacity = opacity,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
    };

    // ---- Microphone ----

    private (FrameworkElement?, string?, string) MicFace(bool both)
    {
        bool muted = !_sample && Host.MicMuted;
        var row = Row(0);
        var mic = MediaGlyph(muted ? "" : "", 15 * K);
        mic.Width = (both ? M.MicKey : M.MicGlyph) * K;
        row.Children.Add(mic);
        string words = muted ? Loc.T("麦克风已静音", "Microphone is muted") : Loc.T("麦克风已打开", "Microphone is on");
        string key = $"{both}|{muted}";
        if (both)
        {
            int? level = null; bool soundMuted = false;
            try { level = _sample ? 60 : (int)Math.Round(AudioMixer.Level() * 100); soundMuted = !_sample && AudioMixer.Muted(); } catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
            string? glyph = M.SoundGlyph(level, soundMuted);
            var speaker = MediaGlyph(glyph switch { "muted" => "", "low" => "", "mid" => "", _ => "" }, 15 * K, glyph is null ? DockReplacementWindowsButtons.Dim : 1);
            speaker.Width = M.MicKey * K;
            row.Children.Add(speaker);
            words += ", " + (glyph == "muted" ? Loc.T("已静音", "Muted") : Loc.T($"音量 {level}%", $"Volume {level}%"));
            key += $"|{glyph}";
        }
        return (row, words, key);
    }

    /// <summary>A click on the song title or the microphone: the key under the pointer, as Crest's widgetKey finds it.</summary>
    public void MediaClick(string id)
    {
        if (!_mediaFaces.TryGetValue(id, out var host)) return;
        double? x = host.IsMouseOver ? Mouse.GetPosition(host).X / K : null;
        switch (M.WidgetKey(id, Variant(id), x))
        {
            case DockFaceKey.Mic: Host.ToggleMicMute(); break;
            case DockFaceKey.Sound:
                try { AudioMixer.SetMuted(!AudioMixer.Muted()); } catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
                break;
            case DockFaceKey key when Host.Media is { Current: { } track } media:
                _ = media.CommandAsync(track.Id, key switch { DockFaceKey.Previous => MediaCommand.Previous, DockFaceKey.Next => MediaCommand.Next, _ => MediaCommand.PlayPause });
                break;
            case null when id == "title": ToggleNowPlaying(host); break;
        }
    }
}
