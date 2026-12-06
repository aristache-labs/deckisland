using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeckIsland;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace ReadmeMedia;

// The review scene's clips: the panel as it moves, written straight to FFmpeg at a steady 30 frames a second on a 16:9 canvas, the
// dock at its top edge as on a screen, with the chapter's name at the bottom. Frames are taken as fast as the panel can be drawn;
// each is repeated until the next one, so the clip keeps real time.
internal sealed partial class Renderer
{
    private const int ClipWidth = 1920, ClipHeight = 1080, ClipFps = 30;
    private const double ClipScale = 2;

    private sealed class Clip(Process ffmpeg, string path)
    {
        public Process Ffmpeg { get; } = ffmpeg;
        public string Path { get; } = path;
        public long Written;
        public double Clock;
        public string Chapter = "";
        public readonly List<object> Chapters = [];
    }

    private Clip StartClip(string name)
    {
        var path = Path.Combine(output, name + ".mp4");
        var start = new ProcessStartInfo("ffmpeg")
        {
            RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true,
            ArgumentList = { "-hide_banner", "-loglevel", "error", "-y", "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{ClipWidth}x{ClipHeight}",
                "-r", ClipFps.ToString(CultureInfo.InvariantCulture), "-i", "-", "-c:v", "libx264", "-preset", "medium", "-crf", "14", "-pix_fmt", "yuv420p",
                "-movflags", "+faststart", path }
        };
        var clip = new Clip(Process.Start(start)!, path);
        HoldClock();
        return clip;
    }

    private void EndClip(Clip clip)
    {
        ReleaseClock();
        clip.Ffmpeg.StandardInput.Close();
        clip.Ffmpeg.WaitForExit();
        if (clip.Ffmpeg.ExitCode != 0) throw new InvalidOperationException("FFmpeg failed on " + clip.Path);
        File.WriteAllText(Path.ChangeExtension(clip.Path, ".json"), JsonSerializer.Serialize(new { seconds = Math.Round(clip.Clock, 2), chapters = clip.Chapters },
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(Path.GetFileName(clip.Path) + $" {clip.Clock:0.0} s");
    }

    private void Chapter(Clip clip, string name)
    {
        clip.Chapter = name;
        clip.Chapters.Add(new { time = Math.Round(clip.Clock, 2), name });
    }

    // Records the given length of clip time, one frame per 1/30 s of it: WPF's clock moves a frame at a time (ReviewClock.cs), the
    // dispatcher gets to run what is waiting (timers, layout, pages being built), and the frame is drawn and written once.
    private async Task Roll(Clip clip, double seconds)
    {
        double start = clip.Clock;
        long due = (long)Math.Round((start + seconds) * ClipFps);
        for (; clip.Written < due; clip.Written++)
        {
            double time = (clip.Written + 1.0) / ClipFps;
            AdvanceClock();
            Equalizer(time);
            _onFrame?.Invoke(time);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            clip.Ffmpeg.StandardInput.BaseStream.Write(ClipFrame(clip.Chapter));
        }
        clip.Clock = start + seconds;
    }

    private Brush? _wallpaper;

    // A dark, quiet backdrop for the clips, and the panel's middle 960 x 540 DIP at its top, drawn in one pass at the clip's size
    // (the stage is wider than the frame; only what shows is drawn).
    private RenderTargetBitmap? _clipBitmap;
    private byte[] ClipFrame(string chapter)
    {
        _stage.UpdateLayout();
        _wallpaper ??= new RadialGradientBrush(Color.FromRgb(0x2B, 0x33, 0x45), Color.FromRgb(0x0E, 0x11, 0x18)) { Center = new Point(.5, .2), GradientOrigin = new Point(.5, .2), RadiusX = .9, RadiusY = 1.1 };
        double width = ClipWidth / ClipScale, height = ClipHeight / ClipScale, left = Math.Max(0, (_stage.ActualWidth - width) / 2);
        double shown = Math.Min(width, _stage.ActualWidth), tall = Math.Min(height, _stage.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(_wallpaper, null, new Rect(0, 0, ClipWidth, ClipHeight));
            dc.PushTransform(new ScaleTransform(ClipScale, ClipScale));
            var stage = new VisualBrush(_stage) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(left, 0, shown, tall), Stretch = Stretch.Fill };
            dc.DrawRectangle(stage, null, new Rect((width - shown) / 2, 0, shown, tall));
            dc.Pop();
            if (chapter.Length > 0)
            {
                var text = new FormattedText(chapter, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    34, Brushes.White, 1);
                var pill = new Rect(64, ClipHeight - 64 - text.Height - 24, text.Width + 48, text.Height + 24);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xB8, 0x10, 0x14, 0x1C)), new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 1), pill, pill.Height / 2, pill.Height / 2);
                dc.DrawText(text, new Point(pill.X + 24, pill.Y + 12));
            }
        }
        _clipBitmap ??= new RenderTargetBitmap(ClipWidth, ClipHeight, 96, 96, PixelFormats.Pbgra32);
        _clipBitmap.Clear();
        _clipBitmap.Render(visual);
        var pixels = new byte[ClipWidth * ClipHeight * 4];
        _clipBitmap.CopyPixels(pixels, ClipWidth * 4, 0);
        return pixels;
    }

    private string T(string zh, string en) => Loc.T(zh, en);

    // Expand into a page, with the toolbar's own slide.
    private async Task Switch(Clip clip, DeckPage page, string chapter, double hold, Action? prepare = null)
    {
        Chapter(clip, chapter);
        SelectPage(page);
        prepare?.Invoke();
        await Roll(clip, .5);
        await Roll(clip, hold);
    }

    // The caption alone, for the parts of a chapter (each readout of the HUD chapter).
    private static void Caption(Clip clip, string text) => clip.Chapter = text;

    // Preview Effects, as Settings > AI usage > Agent Speed > Effects starts it (App.PreviewSpeed): the 20 s sweep through every tier,
    // with the orbs' pulses and the peak burst at 12 s; begun `into` seconds in.
    private void SpeedPreview(double into = 0)
    {
        Program.Call(_deck, "StartSpeedDemo", []);
        Program.SetField(_deck, "_speedDemoStart", Environment.TickCount64 - (long)(into * 1000));
    }

    // The system monitor gets a new reading every second, so its gauges ease and the process list moves.
    private void FeedEverySecond()
    {
        int fed = 0;
        _onFrame = time => { int tick = (int)Math.Floor(time); if (tick > fed) { fed = tick; Program.Call(_deck, "MonitorUpdated", [typeof(MonitorSnapshot)], MonitorSample(tick % 60)); } };
    }

    private async Task Huds(Clip clip, IEnumerable<HudSample> huds, double hold, bool captions = true)
    {
        foreach (var hud in huds)
        {
            if (captions) Caption(clip, T("提示 · ", "HUD · ") + T(hud.Zh, hud.En));
            foreach (var step in hud.Steps)
            {
                ShowHud(step);
                if (hud.Steps.Length > 1) await Roll(clip, step == hud.Steps[^1] ? .2 : hud.Steps.Length > 2 ? .12 : 1.2);
            }
            await Roll(clip, hold);
        }
        EndHud();
        await Roll(clip, .6);
    }

    // Music on the collapsed dock: the playing part with its equalizer, as it shows while a song plays.
    private void DockMusic(bool on)
    {
        _settings.NotchMusic = _settings.NotchEqualizer = on;
        Refresh();
    }

    // The portfolio loop: Agent Speed's effects on the dock and two readouts, then Widgets, the Agent Speed dashboard, the snowing
    // weather, the monitor and the music, and back.
    private async Task LoopClip()
    {
        _settings.Animations = true; _settings.AnimationDuration = 450;
        _deck.SetExpanded(false, true); SelectPage(DeckPage.Widgets);
        await ReadyCollapsed();
        FeedEverySecond();
        SpeedPreview(5);
        var clip = StartClip("loop");
        await Roll(clip, 7.5);
        await Huds(clip, HudSamples().Where(hud => hud.Name is "volume" or "charging"), 1.2, captions: false);
        _deck.SetExpanded(true); SetReading(); Program.Call(_deck, "RenderWidgets", []);
        await Roll(clip, .6);
        await Roll(clip, 2);
        await Switch(clip, DeckPage.AgentSpeed, "", 5.5, () => SpeedPreview(7));
        await Switch(clip, DeckPage.Weather, "", 3, () => { PresentWeather(snowing: true); WeatherPane("Hours"); });
        await Switch(clip, DeckPage.Monitor, "", 3);
        await Switch(clip, DeckPage.Music, "", 3);
        SelectPage(DeckPage.Widgets);
        _deck.SetExpanded(false);
        await Roll(clip, .6);
        await Roll(clip, 1.2);
        _onFrame = null;
        EndClip(clip);
    }

    // The walkthrough: Agent Speed's effects and every readout on the dock, then every page of the toolbar in turn, with the
    // animated ones given time to move.
    private async Task WalkthroughClip()
    {
        _settings.Animations = true; _settings.AnimationDuration = 450;
        _deck.SetExpanded(false, true); SelectPage(DeckPage.Widgets);
        await ReadyCollapsed();
        FeedEverySecond();
        SpeedPreview();
        var clip = StartClip("walkthrough");

        Chapter(clip, T("收起的灵动岛 · Agent Speed 效果", "Collapsed dock · Agent Speed effects"));
        await Roll(clip, 14);
        Chapter(clip, T("提示", "HUDs"));
        await Huds(clip, HudSamples(), 1.5);
        Chapter(clip, T("小组件", "Widgets"));
        _deck.SetExpanded(true); SetReading(); Program.Call(_deck, "RenderWidgets", []);
        await Roll(clip, .6);
        await Roll(clip, 3);
        await Switch(clip, DeckPage.Usage, T("AI 用量与额度", "AI usage and quotas"), 3.2, () => SetSyncRing(.4));
        await Switch(clip, DeckPage.AgentSpeed, T("Agent Speed · 效果预览", "Agent Speed · Preview effects"), 19.5, () => SpeedPreview());
        await Switch(clip, DeckPage.Music, T("音乐与歌词", "Music and lyrics"), 7);
        Chapter(clip, T("灵动岛上的音乐", "Music on the dock"));
        _deck.SetExpanded(false); DockMusic(true); SpeedPreview(9);
        await Roll(clip, .6); await Roll(clip, 5);
        _deck.SetExpanded(true);
        await Switch(clip, DeckPage.Monitor, T("系统监视器", "System monitor"), 7, () => DockMusic(false));
        await Switch(clip, DeckPage.Clipboard, T("剪贴板与文件中转", "Clipboard and file transfer"), 3);
        await Switch(clip, DeckPage.Devices, T("设备电量", "Device batteries"), 2.5);
        await Switch(clip, DeckPage.Weather, T("天气 · 逐小时", "Weather · Hourly"), 2.5, () => { PresentWeather(); WeatherPane("Hours"); });
        Chapter(clip, T("天气 · 多日", "Weather · Daily")); WeatherPane("Days"); await Roll(clip, .5); await Roll(clip, 1.8);
        Chapter(clip, T("天气 · 详情", "Weather · Details")); WeatherPane("Details"); await Roll(clip, .5); await Roll(clip, 1.8);
        Chapter(clip, T("天气 · 下雪", "Weather · Snowing")); PresentWeather(snowing: true); WeatherPane("Hours"); await Roll(clip, .5); await Roll(clip, 5);
        await Switch(clip, DeckPage.Notifications, T("通知", "Notices"), 3);
        var agenda = Program.GetProperty(app, "Agenda")!;
        void Reveal(AgendaView view) => agenda.GetType().GetMethod("Reveal", Program.Any)!.Invoke(agenda, [DateOnly.FromDateTime(DateTime.Today), view, null, _deck]);
        await Switch(clip, DeckPage.Calendar, T("日程 · 事件", "Calendar · Events"), 2.2, () => Reveal(AgendaView.Events));
        Chapter(clip, T("日程 · 待办", "Calendar · To-dos")); Reveal(AgendaView.Todos); await Roll(clip, .5); await Roll(clip, 1.8);
        Chapter(clip, T("日程 · 便签", "Calendar · Note")); Reveal(AgendaView.Note); await Roll(clip, .5); await Roll(clip, 1.5);
        await Switch(clip, DeckPage.Calls, T("通话检查", "Calls"), 2.5);
        await Switch(clip, DeckPage.ScreenTime, T("屏幕使用时间", "Screen time"), 2.5);
        await Switch(clip, DeckPage.Scratchpad, T("草稿本", "Scratchpad"), 2.5);
        await Switch(clip, DeckPage.Converter, T("换算器", "Converter"), 2.5);
        await Switch(clip, DeckPage.Colour, T("取色器", "Color picker"), 2.5);
        // Capture is left to its still: its gallery reads the real Screenshots folder whenever it is drawn again.
        await Switch(clip, DeckPage.Vault, T("保险库 · 密码", "Vault · Passwords"), 2.2, () => { Program.SetField(_deck, "_vaultCodes", false); Program.Call(_deck, "BuildVault", []); });
        Chapter(clip, T("保险库 · 双重验证", "Vault · 2FA")); Program.SetField(_deck, "_vaultCodes", true); Program.Call(_deck, "BuildVault", []);
        await Roll(clip, .5); await Roll(clip, 2);
        Chapter(clip, T("收起", "Collapse"));
        SpeedPreview(9);
        SelectPage(DeckPage.Widgets);
        _deck.SetExpanded(false);
        await Roll(clip, .6);
        await Roll(clip, 1.5);
        _onFrame = null;
        EndClip(clip);
    }
}
