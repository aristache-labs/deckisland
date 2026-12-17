using System.IO;
using DeckIsland.Core;

namespace DeckIsland;

// Showcase mode's starting point (Core.Showcase): a first start in the empty showcase folder turns the Dock on with a rich bar, so
// captures start from a full taskbar and may change its looks freely; every start puts today's invented screen time back.
public partial class App
{
    private void SeedShowcase()
    {
        var now = DateTime.Now;
        Settings.ScreenTimeDate = ScreenTime.DayKey(now);
        Settings.ScreenTimeApps = Showcase.ScreenTimeApps;
        Settings.ScreenTimeHours = Showcase.ScreenTimeHours(now);
        Settings.ScreenTimeHistory = [];
        if (!Store.IsFirstStart) return;
        Settings.DockEnabled = true;
        Settings.WeatherEnabled = true;
        var dock = new DockReplacementSettingsStore(Store.DirectoryPath);
        if (File.Exists(dock.FilePath)) return;
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows), system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var pins = new List<DockPin>
        {
            new(Path.Combine(windows, "explorer.exe"), "File Explorer"),
            new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"), "Microsoft Edge"),
            new(Path.Combine(system, "notepad.exe"), "Notepad"),
            new(Path.Combine(system, "calc.exe"), "Calculator"),
            new(Path.Combine(system, "mspaint.exe"), "Paint"),
        };
        try
        {
            dock.Save(new DockReplacementSettings
            {
                Zones = new(["github"], ["start", "apps"], ["rings", "cpuram", "weather", "title", "tray", "status", "clock", "deckisland"]),
                GithubUser = Showcase.GithubUser,
                Pins = [.. pins.Where(pin => File.Exists(pin.Path))],
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _recordCrash?.Invoke(ex); }
    }
}
