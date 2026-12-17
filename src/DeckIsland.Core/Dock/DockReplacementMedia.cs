namespace DeckIsland.Core;

/// <summary>What a key drawn on a face does.</summary>
public enum DockFaceKey { Toggle, Previous, Next, Mic, Sound }

// The AI and media widgets (Step 26), after Crest's faceKeys.ts, parts.ts, types.ts and statusModel.ts: each version's width, so a new
// song never moves a neighbour; which drawn key a click lands on; the song's caption and how much of it has played; the speaker's glyph.
public static class DockReplacementMedia
{
    /// <summary>A key's column, the round play key, the cover, the room after them, and each version's text column, at scale 1.</summary>
    public const double Key = 22, Disc = 24, Cover = 20, Gap = 6, PlayText = 130, CoverText = 100, TrackText = 132;
    /// <summary>The microphone's glyph, and each glyph's column when the speaker stands beside it.</summary>
    public const double MicGlyph = 16, MicKey = 20;
    /// <summary>The scrolling title's room on the bar, as Crest's titleMax.</summary>
    public const double TitleMax = 160;

    /// <summary>A Now Playing version's width, whatever the song.</summary>
    public static double TrackWidth(string version) => version switch
    {
        "play" => Disc + Gap + PlayText,
        "cover" => Cover + Gap + CoverText + 3 * Key,
        "disc" => Key,
        "track" => TrackText + Gap + Key,
        _ => TitleMax,
    };

    public static double MicWidth(bool both) => both ? 2 * MicKey : MicGlyph;

    private static (double Width, List<(double From, double To, DockFaceKey Key)> Keys) FaceKeys(string id, string version)
    {
        if (id == "mic")
            return version == "both" ? (MicWidth(true), [(0, MicKey, DockFaceKey.Mic), (MicKey, MicWidth(true), DockFaceKey.Sound)]) : (MicWidth(false), [(0, MicGlyph, DockFaceKey.Mic)]);
        if (id != "title" || version == "text") return (0, []);
        double w = TrackWidth(version);
        return version switch
        {
            "play" => (w, [(0, Disc, DockFaceKey.Toggle)]),
            "cover" => (w, [(w - 3 * Key, w - 2 * Key, DockFaceKey.Previous), (w - 2 * Key, w - Key, DockFaceKey.Toggle), (w - Key, w, DockFaceKey.Next)]),
            "disc" => (w, [(0, w, DockFaceKey.Toggle)]),
            "track" => (w, [(w - Key, w, DockFaceKey.Next)]),
            _ => (0, []),
        };
    }

    /// <summary>
    /// The key a click lands on, `x` the pointer in the face's own px from its left (null by keyboard); a key at an edge owns the padding
    /// beyond it. Null where the face has no key; the microphone is all key.
    /// </summary>
    public static DockFaceKey? WidgetKey(string id, string version, double? x)
    {
        var (width, keys) = FaceKeys(id, version);
        if (x is { } at)
            foreach (var (from, to, key) in keys)
                if ((from == 0 || at >= from) && (to == width || at < to)) return key;
        return id == "mic" ? DockFaceKey.Mic : null;
    }

    /// <summary>"Title · Artist", without the parts that are empty.</summary>
    public static string TrackCaption(string? title, string? artist) =>
        string.Join(" · ", new[] { title?.Trim(), artist?.Trim() }.Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>The title over the artist; without a title the artist takes its place, alone.</summary>
    public static (string Top, string Bottom) Lines(string? title, string? artist) =>
        string.IsNullOrWhiteSpace(title) ? ((artist ?? "").Trim(), "") : (title.Trim(), (artist ?? "").Trim());

    /// <summary>How much has played, 0 to 1; null while the length is unknown (a stream).</summary>
    public static double? PlayedShare(TimeSpan position, TimeSpan duration) =>
        duration > TimeSpan.Zero ? Math.Clamp(position / duration, 0, 1) : null;

    /// <summary>The speaker's glyph for a volume 0 to 100: muted, low, mid or high; null while unknown.</summary>
    public static string? SoundGlyph(int? level, bool muted) => level is not { } l ? null : muted || l == 0 ? "muted" : l < 34 ? "low" : l < 67 ? "mid" : "high";
}
