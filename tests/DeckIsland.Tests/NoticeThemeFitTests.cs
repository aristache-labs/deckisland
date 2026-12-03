using DeckIsland.Core;

// W-21: the notices page takes every color from the panel theme. This group holds what the theme side of that has to keep: the keys
// the page reads exist in every built-in theme (and its night look), the colors that stand on the page's fills read there, and a
// theme that leaves a key out or sets it too faint is made readable instead of showing the old constants.
internal static class NoticeThemeFitTests
{
    // Every color the notices page reads from the theme.
    internal static readonly string[] PageKeys =
    [
        "surface", "textPrimary", "textSecondary", "textTertiary", "accent", "onAccent", "danger", "success", "caution", "working", "reminder",
        "hairline", "fill", "fillSelected", "hover", "pressed"
    ];

    internal static void Run(Action<string, bool> check)
    {
        var looks = PanelThemes.BuiltIns.SelectMany(theme => theme.File.Night is null
            ? new[] { (Theme: theme, Night: false) } : [(theme, false), (theme, true)]).ToList();

        // Every built-in theme writes the page's keys itself, in its night look as well: a key left out would come from the dark
        // theme, whose colors say nothing about this theme's surface.
        var missing = new List<string>();
        foreach (var (theme, night) in looks)
        {
            var layer = night ? theme.File.Night! : theme.File;
            var written = (layer.Colors ?? []).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var key in new[] { "success", "caution", "working", "reminder" }.Concat(night ? [] : PageKeys))
                if (!written.Contains(key)) missing.Add($"{theme.Id}{(night ? " (night)" : "")}.{key}");
        }
        check("Every built-in theme writes the keys the notices page reads, in both looks" + (missing.Count > 0 ? ": " + string.Join(", ", missing) : ""), missing.Count == 0);
        check("Every resolved built-in palette has the page's keys", looks.All(look => PageKeys.All(key => PanelThemes.Resolve(look.Theme, look.Night).Colors.ContainsKey(key))));
        check("The theme template lists success, caution, working and reminder", PanelThemes.Parse(PanelThemes.Template).Colors is { } template && template.ContainsKey("success") && template.ContainsKey("caution") && template.ContainsKey("working") && template.ContainsKey("reminder"));
        check("Success, caution, working and reminder are tokens held to the body-text minimum on the surface and pop-ups",
            PanelThemes.Tokens.Where(token => token.Key is "success" or "caution" or "working" or "reminder").All(token => token.Minimum == PanelThemes.TextContrast && token.Against == PanelThemeBackdrop.SurfaceAndPopup)
            && PanelThemes.Tokens.Count(token => token.Key is "success" or "caution" or "working" or "reminder") == 4);

        // What the page draws on its fills, in every built-in theme and look, measured as ThemeCoverageTests measures the panel.
        var failures = new List<string>();
        foreach (var (theme, night) in looks)
        {
            var palette = PanelThemes.Resolve(theme, night);
            string name = theme.Id + (night ? " (night)" : "");
            var popup = palette["popup"].Over(palette.Surface);
            foreach (var (what, color, minimum, backgrounds) in new (string, ThemeColor, double, IReadOnlyList<ThemeColor>)[]
            {
                ("success", palette["success"], PanelThemes.TextContrast, [.. palette.SurfaceStops, popup]),
                ("caution", palette["caution"], PanelThemes.TextContrast, [.. palette.SurfaceStops, popup]),
                // step 6: the notices page's text on its fills (tertiary on the fill, secondary on hover, the selected row and
                // pressed, primary on the selected row and pressed) comes with that page and the theme rule it needs (BrimDeck's
                // W-21 fills in PanelThemes.Build); DeckIsland's themes are not tuned for it yet.
            })
            {
                double ratio = color.MinimumContrast(backgrounds);
                if (ratio < minimum - .005) failures.Add($"{name}: {what} {ratio:0.00} < {minimum}");
            }
            // The built-in themes are written to pass as they are.
            if (palette.Adjustments.Any(a => a.Key is "success" or "caution" or "working" or "reminder")) failures.Add($"{name}: adjusted " + string.Join(", ", palette.Adjustments.Select(a => a.Key)));
        }
        check("Every built-in theme's state colors read on its surface and pop-ups, as written" + (failures.Count > 0 ? ": " + string.Join("; ", failures) : ""), failures.Count == 0);

        // step 6: a tertiary text too faint for the fill, and a secondary text too faint for the pressed fill, are moved with the
        // notices page's theme rule (see above).

        // A custom theme that sets neither state color (it starts from the dark theme's) on a light surface still gets readable ones.
        var light = PanelThemes.Build("custom-light", new PanelThemeFile { Colors = new() { ["surface"] = "#FFFFFF", ["popup"] = "#FFFFFF", ["textPrimary"] = "#101010" } });
        check("A custom theme without the state colors gets readable ones on its own surface",
            light["success"].MinimumContrast(light.SurfaceStops) >= PanelThemes.TextContrast - .005 && light["caution"].MinimumContrast(light.SurfaceStops) >= PanelThemes.TextContrast - .005
            && light.Adjustments.Any(a => a.Key == "success") && light.Adjustments.Any(a => a.Key == "caution"));
        var darkCustom = PanelThemes.Build("custom-dark", new PanelThemeFile { Colors = new() { ["surface"] = "#101014" } });
        check("A custom theme on a dark surface keeps the dark theme's state colors",
            darkCustom["success"] == PanelThemes.Resolve(PanelThemes.BuiltIn(PanelThemes.Dark)!)["success"] && darkCustom["caution"] == PanelThemes.Resolve(PanelThemes.BuiltIn(PanelThemes.Dark)!)["caution"]);

        Sources(check);

        // High contrast sets both from the system's colors.
        var contrast = PanelThemes.HighContrast(ThemeColor.Parse("#000000"), ThemeColor.Parse("#FFFFFF"), ThemeColor.Parse("#3FF23F"), ThemeColor.Parse("#1AEBFF"), ThemeColor.Parse("#000000"));
        check("High contrast draws the page's states in the window text", contrast["success"] == ThemeColor.Parse("#FFFFFF") && contrast["caution"] == ThemeColor.Parse("#FFFFFF"));
    }

    // The page's code takes its colors from the theme: no color literals in the sources that draw the notices page, its letter plate,
    // its badges and its page in the settings, the states come from their own tokens, and the foot's fade is a mask.
    private static void Sources(Action<string, bool> check)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeckIsland.sln"))) dir = dir.Parent;
        if (dir is null) { check("The source tree is found for the notices page's sources", false); return; }
        string Source(string name) => File.ReadAllText(Path.Combine(dir.FullName, "src", "DeckIsland", name));
        // step 5/6: MainWindow.Notices.cs, MainWindow.NoticeFilter.cs, SettingsNotices.cs and NoticePanels.cs join once the notices page and its settings are ported.
        var files = new[] { "NoticeLetter.cs", "NoticeBadges.cs" };
        // A color written out: "#RGB", "#RRGGBB", "#AARRGGBB", Color.FromRgb, a named Colors or Brushes member (Transparent aside).
        var literal = new System.Text.RegularExpressions.Regex(@"""#[0-9A-Fa-f]{3,8}""|\bColor\.FromRgb\(|\bColors\.(White|Black|Red|Green|Blue|Gray|Grey|Yellow|Orange|Purple|Pink|Cyan|Magenta|Brown|Silver|Gold)\b|\bBrushes\.(White|Black|Red|Green|Blue|Gray|Grey|Yellow|Orange|Purple|Pink|Cyan|Magenta|Brown|Silver|Gold)\b");
        var found = new List<string>();
        foreach (var file in files)
        {
            var text = Source(file);
            foreach (System.Text.RegularExpressions.Match match in literal.Matches(text))
                found.Add($"{file}: {match.Value} (line {text[..match.Index].Count(c => c == (char)10) + 1})");
        }
        check("The notices page's sources have no color literals" + (found.Count > 0 ? ": " + string.Join(", ", found) : ""), found.Count == 0);

        // step 5/6: the notices page's and its settings page's source checks come with those pages.
        var letter = Source("NoticeLetter.cs");
        check("The letter on a plate is made readable on the plate", letter.Contains("EnsureContrast(plateOver"));
    }
}
