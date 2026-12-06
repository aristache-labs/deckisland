using System.IO;
using System.Reflection;
using System.Text.Json;
using DeckIsland;
using DeckIsland.Core;

namespace ReadmeMedia;

// The README's own images in the running DeckIsland's look: the five collapsed styles, the dock's parts (lyrics, devices, the
// quota notice, clock styles), every built-in panel theme on the Widgets page, and Liquid Glass at 45 % clarity collapsed and open.
// Written to readme/ in the review's output; media-review/tools/stage.py lays out the grids.
internal sealed partial class Renderer
{
    private const int GlassClarity = 45;

    private async Task ReadmeSet(double scale)
    {
        var folder = Path.Combine(output, "readme");
        Directory.CreateDirectory(folder);
        _settings.Animations = false;
        SelectPage(DeckPage.Widgets);
        _deck.SetExpanded(false, true);

        async Task Collapsed(string name, CompactStyle style, bool minimal)
        {
            _settings.Style = style;
            _settings.NotchMinimal = minimal && style == CompactStyle.Notch;
            _settings.CapsuleMinimal = minimal && style == CompactStyle.Capsule;
            await ReadyCollapsed();
            await Save(Path.Combine("readme", name), scale);
        }
        // The capsule as the notch is in screenshot 8: no song, no transfer, no devices, so minimal falls back to its two items.
        var capsule = (_settings.CapsuleMusic, _settings.CapsuleEqualizer, _settings.CapsuleTransfer, _settings.CapsuleDevices);
        _settings.CapsuleMusic = _settings.CapsuleEqualizer = _settings.CapsuleTransfer = _settings.CapsuleDevices = false;
        await Collapsed("style-notch", CompactStyle.Notch, false);
        await Collapsed("style-capsule", CompactStyle.Capsule, false);
        await Collapsed("style-line", CompactStyle.Line, false);
        await Collapsed("style-notch-minimal", CompactStyle.Notch, true);
        await Collapsed("style-capsule-minimal", CompactStyle.Capsule, true);
        await Collapsed("style-notch", CompactStyle.Notch, false);
        (_settings.CapsuleMusic, _settings.CapsuleEqualizer, _settings.CapsuleTransfer, _settings.CapsuleDevices) = capsule;

        // A song playing, its lyric line on the dock.
        var text = _settings.MusicText;
        _settings.MusicText = CompactMusicText.Lyrics; DockMusic(true);
        await ReadyCollapsed();
        await Save(Path.Combine("readme", "compact-lyrics"), scale, .9);
        _settings.MusicText = text; DockMusic(false);

        // The devices' battery rings and the file transfer's count.
        _settings.NotchDevices = _settings.NotchTransfer = true;
        await ReadyCollapsed();
        await Save(Path.Combine("readme", "compact-devices"), scale);
        _settings.NotchDevices = _settings.NotchTransfer = false;

        await ThemeSet(folder, scale);
        await QuotaAlert(scale);
        // The speed preview lasts 20 s: begun again as the other dock pictures have it, it runs through the four clock samples.
        StartSpeed(); await Task.Delay(1500);
        await ClockStyles();
    }

    private async Task ThemeSet(string folder, double scale)
    {
        var theme = Type.GetType("DeckIsland.PanelTheme, DeckIsland.UI")!;
        var use = theme.GetMethod("Use", Program.Any)!;
        void Use(string id) { _settings.PanelTheme = id; use.Invoke(null, [_settings, false, false]); Refresh(); }
        async Task Open()
        {
            _deck.SetExpanded(true, true); SelectPage(DeckPage.Widgets);
            await Settle(); SetReading(); Program.Call(_deck, "RenderWidgets", []);
        }

        // Every built-in theme as the theme page lists it: Liquid Glass once (it follows Windows' light or dark), then the others.
        var order = (string[])typeof(PanelThemes).GetField("BuiltInOrder", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        string[] ids = [.. order.Take(2), PanelThemes.GlassAuto, .. order.Skip(2).Where(id => id is not (PanelThemes.GlassLight or PanelThemes.GlassDark))];
        // The Island Holiday themes show their day look whenever this runs: the day begins an hour before now and lasts twelve hours.
        var daylight = _settings.ThemeDaylight;
        var dawn = TimeSpan.FromHours((DateTime.Now.Hour + 23) % 24);
        _settings.ThemeDaylight = PanelThemes.FormatDaylight(dawn, TimeSpan.FromHours((dawn.Hours + 12) % 24));
        var list = new List<object>();
        foreach (var id in ids)
        {
            Use(id == PanelThemes.GlassAuto ? PanelThemes.GlassDark : id);
            await Open();
            await Save(Path.Combine("readme", "theme-" + id), scale);
            list.Add(new { id, file = "theme-" + id + ".png", title = id == PanelThemes.GlassAuto ? Loc.T("液态玻璃", "Liquid Glass") : PanelThemes.BuiltIn(id)?.DisplayName ?? id });
        }
        File.WriteAllText(Path.Combine(folder, "themes.json"), JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        _settings.ThemeDaylight = daylight;

        // Liquid Glass at 45 % clarity, collapsed and open.
        var clarity = _settings.GlassTransparency;
        _settings.GlassTransparency = GlassClarity;
        Use(PanelThemes.GlassDark);
        await Open();
        await Save(Path.Combine("readme", "glass-open"), scale);
        _deck.SetExpanded(false, true);
        await ReadyCollapsed();
        // The theme's change rebuilds the row once more after the first round; the second brings the orbs' and readings' figures back.
        await ReadyCollapsed();
        await Save(Path.Combine("readme", "glass-collapsed"), scale);
        _settings.GlassTransparency = clarity;
        Use("github-dark");
        _deck.SetExpanded(false, true);
        await ReadyCollapsed();
    }
}
