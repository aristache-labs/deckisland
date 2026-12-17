using DeckIsland.Core;

// Showcase mode (Core.Showcase): its own data folder and instance names behind one switch, and invented content that is never empty.
internal static class ShowcaseTests
{
    internal static void Run(Action<string, bool> check)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        bool was = Showcase.On;
        try
        {
            Showcase.On = false;
            check("Showcase off keeps the usual data folder and instance names",
                Showcase.DataFolder == Path.Combine(local, "DeckIsland") && Showcase.InstanceTag == "");
            var real = Showcase.SampleMonitor() with { Processes = Reading<ProcessList>.Unavailable("x") };
            check("Showcase off leaves the system readings as read", ReferenceEquals(Showcase.Monitor(real), real));

            Showcase.On = true;
            check("Showcase uses its own data folder beside the usual one",
                Showcase.DataFolder == Path.Combine(local, Showcase.FolderName) && Showcase.FolderName != "DeckIsland");
            check("Showcase uses its own instance names", Showcase.InstanceTag.Length > 0);
            check("Showcase swaps the program list and keeps the live readings",
                Showcase.Monitor(real) is { Processes.OrDefault.Top.Count: > 0 } shown && ReferenceEquals(shown.Cpu.OrDefault, real.Cpu.OrDefault));
        }
        finally { Showcase.On = was; }

        var now = new DateTime(2026, 12, 18, 11, 7, 0);
        var agenda = Showcase.Agenda(now);
        check("Showcase agenda has events today and tomorrow, to-dos and a note",
            agenda.Events.Count(e => e.Start.Date == now.Date) >= 3 && agenda.Events.Any(e => e.Start.Date == now.Date.AddDays(1))
            && agenda.Todos.Count >= 3 && agenda.Notes.Count == 1 && agenda.Events.All(e => e.End > e.Start && e.Remind is null));
        check("Showcase notices come from invented apps", Showcase.Notices(now).Count >= 3 && Showcase.Notices(now).All(n => n.AppKey.StartsWith("cli:showcase-")));
        check("Showcase Wi-Fi lists its connected network among several",
            Showcase.WifiNetworks.Count >= 4 && Showcase.WifiNetworks.Any(n => n.Ssid == Showcase.Ssid) && Showcase.Bluetooth.Count > 0 && Showcase.Devices.Count > 0);
        var weather = Showcase.Weather(Showcase.Place);
        check("Showcase weather is for its invented city with a forecast", weather.Place.Name == "Lisbon" && weather.Days.Count >= 5 && weather.Hours.Count > 0);
        var track = Showcase.Track(DateTimeOffset.UtcNow);
        check("Showcase song plays within its length", track.Title.Length > 0 && track.Position(DateTimeOffset.UtcNow) <= track.Duration);
        var usage = Showcase.Usage(DateTimeOffset.Now);
        check("Showcase quotas include Claude and Codex", usage.Any(s => s.Id == ProviderId.Claude && s.Quotas.Count == 2) && usage.Any(s => s.Id == ProviderId.Codex));
        var late = Showcase.Agenda(now.Date.AddHours(23.9));
        check("Showcase agenda late in the day keeps its events within today", late.Events.All(e => e.End > e.Start && e.Start.Date <= now.Date.AddDays(1) && (e.Start.Date > now.Date || e.End.Date == now.Date)));
        var days = Showcase.Contributions(DateOnly.FromDateTime(now));
        check("Showcase GitHub year ends today with some activity", days[^1].Date == DateOnly.FromDateTime(now) && days.Count > 360 && days.Any(d => d.Level == 4));
        check("Showcase rates parse in the exchange source's format",
            ExchangeRates.ParseRates(Showcase.RatesJson(DateOnly.FromDateTime(now)), "EUR").Any(r => r.Code == "USD" && r.Rate > 0));
        check("Showcase screen time is non-empty", Showcase.ScreenTimeApps.Count > 0 && Showcase.ScreenTimeHours(now).Sum() > 0);
        check("Showcase names a window by its program", Showcase.WindowTitle(@"C:\Apps\chrome.exe") == "Chrome");
    }
}
