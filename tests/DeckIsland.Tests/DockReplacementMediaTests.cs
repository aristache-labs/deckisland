using DeckIsland.Core;
using M = DeckIsland.Core.DockReplacementMedia;

internal static class DockReplacementMediaTests
{
    public static void Run(Action<string, bool> check)
    {
        check("Dock media: version widths", M.TrackWidth("play") == 160 && M.TrackWidth("cover") == 192 && M.TrackWidth("disc") == 22
            && M.TrackWidth("track") == 160 && M.MicWidth(true) == 40 && M.MicWidth(false) == 16);
        check("Dock media: cover keys", M.WidgetKey("title", "cover", 5) is null && M.WidgetKey("title", "cover", 127) == DockFaceKey.Previous
            && M.WidgetKey("title", "cover", 150) == DockFaceKey.Toggle && M.WidgetKey("title", "cover", 300) == DockFaceKey.Next);
        check("Dock media: edge keys own the padding", M.WidgetKey("title", "play", -4) == DockFaceKey.Toggle && M.WidgetKey("title", "play", 40) is null
            && M.WidgetKey("title", "track", 158) == DockFaceKey.Next && M.WidgetKey("title", "disc", 10) == DockFaceKey.Toggle);
        check("Dock media: the text version has no keys", M.WidgetKey("title", "text", 10) is null && M.WidgetKey("title", "cover", null) is null);
        check("Dock media: the microphone is all key", M.WidgetKey("mic", "mic", null) == DockFaceKey.Mic
            && M.WidgetKey("mic", "both", 5) == DockFaceKey.Mic && M.WidgetKey("mic", "both", 30) == DockFaceKey.Sound);
        check("Dock media: captions", M.TrackCaption(" Song ", "Band") == "Song · Band" && M.TrackCaption("", "Band") == "Band"
            && M.Lines("", "Band") == ("Band", "") && M.Lines("Song", "Band") == ("Song", "Band"));
        check("Dock media: played share", M.PlayedShare(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(120)) == 0.25
            && M.PlayedShare(TimeSpan.FromSeconds(30), TimeSpan.Zero) is null && M.PlayedShare(TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(120)) == 1);
        check("Dock media: speaker glyphs", M.SoundGlyph(0, false) == "muted" && M.SoundGlyph(50, true) == "muted" && M.SoundGlyph(20, false) == "low"
            && M.SoundGlyph(50, false) == "mid" && M.SoundGlyph(90, false) == "high" && M.SoundGlyph(null, false) is null);
    }
}
