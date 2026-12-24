using System.Windows;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// Carries out a row of the new Dock's search (Crest's search/run.ts): the bar's settings through the Dock session, so the bars and an
// open Settings follow at once; the volume through Windows; apps, files and paths with their app; the web in the browser.
internal static class DockReplacementSearchRun
{
    public static void Run(App app, DockSearchAction action)
    {
        switch (action.Do)
        {
            case DockSearchDo.Copy: Clipboard.SetText(action.Text); break;
            case DockSearchDo.App or DockSearchDo.File or DockSearchDo.Path: DockAppWindows.Launch(action.Text); break;
            case DockSearchDo.Window:
                var window = (nint)long.Parse(action.Text, System.Globalization.CultureInfo.InvariantCulture);
                if (DockAppWindows.Exists(window)) DockAppWindows.Focus(window);
                else app.DockAlert("search-window", Loc.T("窗口已关闭", "That window has closed"), null);
                break;
            case DockSearchDo.Reveal: DockAppWindows.OpenFileLocation(action.Text); break;
            case DockSearchDo.Web: DockAppWindows.Launch("https://www.bing.com/search?q=" + Uri.EscapeDataString(action.Text)); break;
            case DockSearchDo.Settings: app.OpenSettingsPage(Page(action.Text)); break;
            case DockSearchDo.Widget:
                app.DockReplacement.Edit(s => s.Zones = action.Number > 0 ? DockReplacementItems.Add(s.Zones, action.Text, DockZone.Right) : DockReplacementItems.Remove(s.Zones, action.Text));
                break;
            case DockSearchDo.Set or DockSearchDo.Nudge or DockSearchDo.Toggle: Change(app, action); break;
            case DockSearchDo.Command: Command(app, DockSmart.Parse(action.Text)); break;
        }
    }

    private static int Page(string page) => page switch
    {
        "appearance" => SettingsWindow.DockAppearancePage,
        "items" => SettingsWindow.DockItemsPage,
        _ => SettingsWindow.DockSettingsPage,
    };

    private static void Change(App app, DockSearchAction a)
    {
        var spec = DockReplacementSearch.Settings.First(s => s.Id == a.Setting);
        if (a.Setting == DockSettingId.Volume)
        {
            using var volume = SystemVolume.Open();
            if (volume is null) return;
            double now = volume.Level * 100;
            volume.Level = (a.Do == DockSearchDo.Nudge ? DockReplacementSearch.Nudged(spec, now, (int)a.Number) : DockReplacementSearch.Clamp(spec, a.Number)) / 100f;
            return;
        }
        int Number(double now) => a.Do == DockSearchDo.Nudge ? DockReplacementSearch.Nudged(spec, now, (int)a.Number) : DockReplacementSearch.Clamp(spec, a.Number);
        bool Flip(bool now) => a.Do == DockSearchDo.Set ? a.Number > 0 : !now;
        app.DockReplacement.Edit(s =>
        {
            switch (a.Setting)
            {
                case DockSettingId.Height: s.Height = Number(s.Height); break;
                case DockSettingId.IconSize: s.IconSize = Number(s.IconSize); break;
                case DockSettingId.WidgetSize: s.WidgetScale = Number(s.WidgetScale); break;
                case DockSettingId.Transparency: s.Transparency = Number(s.Transparency); break;
                case DockSettingId.Glass: s.Glass = a.Choice switch { "glass" => DockBarGlass.Glass, "plus" => DockBarGlass.LiquidGlassPlus, _ => DockBarGlass.Off }; break;
                case DockSettingId.AutoHide: s.AutoHide = Flip(s.AutoHide); break;
                case DockSettingId.BatteryPercent: s.BatteryPercentage = Flip(s.BatteryPercentage); break;
                case DockSettingId.ClockSeconds: s.ClockSeconds = Flip(s.ClockSeconds); break;
            }
        });
    }

    private static void Command(App app, DockCommand c)
    {
        var height = DockReplacementSearch.Settings.First(s => s.Id == DockSettingId.Height);
        switch (c.Kind)
        {
            case DockCommandKind.Mute: DockAiRun.Mute(c.On); break;
            case DockCommandKind.Brightness: DockAiRun.Brightness(app, c.Number); break;
            case DockCommandKind.Edge: app.DockReplacement.Edit(s => s.Edge = c.Edge); break;
            case DockCommandKind.Bigger: app.DockReplacement.Edit(s => s.Height = DockReplacementSearch.Nudged(height, s.Height, 3)); break;
            case DockCommandKind.Smaller: app.DockReplacement.Edit(s => s.Height = DockReplacementSearch.Nudged(height, s.Height, -3)); break;
            case DockCommandKind.AutoHide: app.DockReplacement.Edit(s => s.AutoHide = c.On); break;
            case DockCommandKind.OpenSettings: app.OpenSettingsPage(SettingsWindow.DockSettingsPage); break;
            case DockCommandKind.OpenWidgets: app.OpenSettingsPage(SettingsWindow.DockItemsPage); break;
            case DockCommandKind.TaskManager: DockAppWindows.Launch("taskmgr.exe"); break;
            case DockCommandKind.Volume:
                using (var volume = SystemVolume.Open()) if (volume is not null) volume.Level = Math.Clamp(c.Number, 0, 100) / 100f;
                break;
        }
    }
}
