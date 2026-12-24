using System.IO.Compression;
using System.Net;
using DeckIsland.Core;
using DeckIsland.Core.ClipboardSync;
using Seen = DeckIsland.Core.ScreenPolicy.Seen;

// Bounce, themes by the sun, one window rule for all monitors, and break reminders.
internal static class SecondBatchTests
{
    // A 60 x 4 BGR32 picture, black on the left half and white on the right.
    private static void Frost(Action<string, bool> check)
    {
        const int w = 60, h = 4;
        byte[] Fill(Func<int, (byte B, byte G, byte R)> colour)
        {
            var p = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) (p[i * 4], p[i * 4 + 1], p[i * 4 + 2]) = colour(i % w);
            return p;
        }
        byte[] Blur(byte[] source, double radius) { var to = new byte[source.Length]; new DockGlassBlur().Run(source, to, w, h, radius); return to; }
        byte[] edge = Fill(x => x < w / 2 ? ((byte)0, (byte)0, (byte)0) : ((byte)255, (byte)255, (byte)255)), soft = Blur(edge, 4.5);
        var ramp = Enumerable.Range(0, w).Select(x => (int)soft[(w + x) * 4]).ToArray();
        check("The frost turns a hard edge into an even ramp", ramp[0] == 0 && ramp[w - 1] == 255
            && ramp.Zip(ramp.Skip(1)).All(p => p.Second >= p.First && p.Second - p.First < 60) && ramp.Count(v => v is > 5 and < 250) >= 8);
        byte[] grey = Fill(_ => (90, 90, 90)), teal = Fill(_ => (150, 140, 60));
        check("The frost leaves a flat grey alone, no Frost blurs nothing, and colours get richer",
            Blur(grey, 6.3).SequenceEqual(grey) && Blur(edge, 0).SequenceEqual(edge) && Blur(teal, 3)[2] < 60 && Blur(teal, 3)[0] > 150);

        string folder = Directory.CreateTempSubdirectory("deckisland-frost").FullName;
        try
        {
            var store = new DockReplacementSettingsStore(folder);
            int Load(string json) { File.WriteAllText(store.FilePath, json); return store.Load().GlassFrost; }
            check("A Frost of 0 saved before it blurred becomes the default, a chosen value stays",
                Load("""{"SchemaVersion":1,"GlassFrost":0}""") == DockReplacementSettings.DefaultGlassFrost && Load("""{"SchemaVersion":1,"GlassFrost":75}""") == 75);
            File.Delete(store.FilePath);
            store.Save(new DockReplacementSettings { GlassFrost = 0 });
            check("A Frost of 0 chosen now stays 0", store.Load().GlassFrost == 0);
        }
        finally { Directory.Delete(folder, true); }
    }

    internal static void Run(Action<string, bool> check)
    {
        Frost(check);
        var lit = DockGlassEdge.At(1, -.707, -.707, 56, 25, 1, 1);
        var back = DockGlassEdge.At(5, .707, .707, 56, 25, 1, 1);
        var middle = DockGlassEdge.At(28, 0, -1, 56, 25, 1, 1);
        check("Liquid Glass +'s edge bends and splits at the rim, is lit from the top left and leaves the middle alone",
            lit.Travel > back.Travel && back.Travel > 0 && lit.Split > 0 && lit.Light > .3 && back.Light < 0
            && middle.Travel == 0 && middle.Split == 0 && Math.Abs(middle.Light) < .001
            && DockGlassEdge.At(1, -.707, -.707, 56, 25, 0, 0) == (0, 0, 0));
        Bounce(check); Sun(check); SharedRule(check); Breaks(check); Checklists(check); Currencies(check); Folders(check); Hidden(check); Search(check); Backup(check); Lyric(check).GetAwaiter().GetResult(); Phone(check).GetAwaiter().GetResult(); Ai(check).GetAwaiter().GetResult(); Settings(check);
    }

    private static void Bounce(Action<string, bool> check)
    {
        double Peak() => Enumerable.Range(1, 200).Max(i => DockReplacementMotion.Spring(i / 100.0, 0.4, 0.3));
        bool with = Peak() > 1.001;
        DockReplacementMotion.Bounces = false;
        try
        {
            double x = 0, v = 0, magnified = 0;
            for (int i = 0; i < 200; i++) { DockReplacementMotion.SpringStep(ref x, ref v, 1, 0.01, 0.4, 0.3); magnified = Math.Max(magnified, x); }
            check("Bounce off: springs reach their end and never pass it; the icon magnifier keeps its own choice",
                with && Peak() <= 1 && DockReplacementMotion.Spring(2, 0.4, 0.3) > 0.999 && magnified > 1.001);
        }
        finally { DockReplacementMotion.Bounces = true; }
    }

    private static void Sun(Action<string, bool> check)
    {
        var bucharest = new WeatherPoint("Bucharest", 44.43, 26.10);
        var zone = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(2), "t", "t");
        string hours = PanelThemes.ResolveSun("sun", new DateTime(2026, 12, 24, 12, 0, 0), bucharest, zone);
        check("Themes by the sun: the day runs from sunrise to sunset at the weather's place", hours is ['0', '7', ':', '4' or '5', _, '-', '1', '6', ':', '3' or '4', _]);
        check("Themes by the sun: without a place, or where the sun does not rise, the theme's own hours",
            PanelThemes.ResolveSun("sun", new DateTime(2026, 12, 24), null, zone) == ""
            && PanelThemes.ResolveSun("sun", new DateTime(2026, 12, 24), new WeatherPoint("Tromso", 69.65, 18.96), zone) == ""
            && PanelThemes.ResolveSun("sun", new DateTime(2026, 6, 21), new WeatherPoint("Tromso", 69.65, 18.96), zone) == "");
        check("Themes by the sun: other settings pass unchanged, and the choice is kept",
            PanelThemes.ResolveSun("system", DateTime.Now, bucharest, zone) == "system" && PanelThemes.ResolveSun("07:00-19:00", DateTime.Now, bucharest, zone) == "07:00-19:00"
            && PanelThemes.NormalizeDaylightSetting(" Sun ") == "sun");
    }

    private static void SharedRule(Action<string, bool> check)
    {
        static Seen On(ScreenContext context, string app, ScreenContext kind = ScreenContext.Desktop) => new(context, app, "", kind);
        var desktop = On(ScreenContext.Desktop, "own");
        check("Same rule on all: the strongest window wins, with its app",
            ScreenPolicy.Strongest(desktop, [On(ScreenContext.Maximized, "a"), On(ScreenContext.Exclusive, "game"), On(ScreenContext.Borderless, "b")]).App == "game"
            && ScreenPolicy.Strongest(desktop, [On(ScreenContext.BackgroundFullscreen, "film", ScreenContext.Borderless), On(ScreenContext.Maximized, "a")]).App == "film");
        check("Same rule on all: an equal window leaves the island its own, and a window over another island does not count",
            ScreenPolicy.Strongest(On(ScreenContext.Maximized, "own"), [On(ScreenContext.Maximized, "a")]).App == "own"
            && ScreenPolicy.Strongest(desktop, [On(ScreenContext.Occupied, "a")]).App == "own" && ScreenPolicy.Strongest(desktop, []).App == "own");
    }

    private static void Breaks(Action<string, bool> check)
    {
        var minute = TimeSpan.FromMinutes(1);
        static bool Free() => false;
        static List<(int Minute, BreakKind Kind)> Run(BreakReminders breaks, int minutes, Func<int, TimeSpan>? idle = null, Func<int, bool>? held = null)
        {
            var told = new List<(int, BreakKind)>();
            for (int i = 1; i <= minutes; i++)
                if (breaks.Tick(TimeSpan.FromMinutes(1), idle?.Invoke(i) ?? TimeSpan.Zero, 20, 60, () => held?.Invoke(i) ?? false) is { } kind) told.Add((i, kind));
            return told;
        }
        check("Breaks: the eyes every 20 minutes, a rest every hour instead of the third",
            Run(new(), 80).SequenceEqual([(20, BreakKind.Eyes), (40, BreakKind.Eyes), (60, BreakKind.Rest), (80, BreakKind.Eyes)]));
        check("Breaks: time away starts both counts over", Run(new(), 40, idle: i => i == 15 ? TimeSpan.FromMinutes(4) : TimeSpan.Zero).SequenceEqual([(35, BreakKind.Eyes)]));
        check("Breaks: a due one waits and then shows once", Run(new(), 40, held: i => i < 30).SequenceEqual([(30, BreakKind.Eyes)]));
        var slept = new BreakReminders();
        Run(slept, 19);
        check("Breaks: a sleep in between is time away", slept.Tick(TimeSpan.FromHours(8), TimeSpan.Zero, 20, 60, Free) is null && slept.Tick(minute, TimeSpan.Zero, 20, 60, Free) is null);
    }

    private static string Applied(string text, NoteEdit edit) => text[..edit.Start] + edit.Text + text[(edit.Start + edit.Length)..];

    private static void Checklists(Action<string, bool> check)
    {
        string open = NoteChecklist.Open, done = NoteChecklist.Done;
        string three = "milk\r\n\r\n" + done + "bread";
        string listed = Applied(three, NoteChecklist.Toggle(three, 0, three.Length));
        check("Checklist: selected lines get a box, a ticked one stays ticked and a blank line stays blank", listed == open + "milk\r\n\r\n" + done + "bread");
        check("Checklist: again takes the boxes away, and the line breaks stay", Applied(listed, NoteChecklist.Toggle(listed, 0, listed.Length)) == "milk\r\n\r\nbread");
        check("Checklist: an empty note starts a list with the caret after the box", NoteChecklist.Toggle("", 0, 0) is { Text: var first, Caret: 2 } && first == open);
        check("Checklist: only the line with the caret changes, and the caret moves with it",
            NoteChecklist.Toggle("a\r\nbc\r\nd", 4, 0) is var one && Applied("a\r\nbc\r\nd", one) == "a\r\n" + open + "bc\r\nd" && one.Caret == 6);
        check("Checklist: a box ticks and clears, and one inside a line is only text",
            NoteChecklist.Tick("x\n" + open + "a", 2) is { } tick && Applied("x\n" + open + "a", tick) == "x\n" + done + "a"
            && NoteChecklist.Tick(done + "a", 0) is { } clear && Applied(done + "a", clear) == open + "a"
            && NoteChecklist.Tick("x " + open, 2) is null && NoteChecklist.Tick("", 0) is null && NoteChecklist.Tick(open + "a", 1) is null);
        string item = done + "ab";
        check("Checklist: Enter starts the next item, also in the middle of one",
            NoteChecklist.Enter(item, 4, "\r\n") is { } next && Applied(item, next) == item + "\r\n" + open && next.Caret == 8
            && NoteChecklist.Enter(item, 3, "\r\n") is { } split && Applied(item, split) == done + "a\r\n" + open + "b");
        check("Checklist: Enter in an empty item ends the list, and elsewhere is just Enter",
            NoteChecklist.Enter(item + "\r\n" + open, 8, "\r\n") is { } end && Applied(item + "\r\n" + open, end) == item + "\r\n"
            && NoteChecklist.Enter("ab", 1, "\r\n") is null && NoteChecklist.Enter(item, 0, "\r\n") is null);
    }

    private static void Currencies(Action<string, bool> check)
    {
        var settings = new DeckSettings { ConverterMoreCurrencies = ["ron", "RON", "not a code", "GBP", "CHF", "JPY", "PLN", "HUF", "CZK"] };
        settings.Normalize();
        var none = new DeckSettings { ConverterMoreCurrencies = null! };
        none.Normalize();
        check("Converter: further currencies are repaired: real codes, once each, no more than six",
            settings.ConverterMoreCurrencies.SequenceEqual(["RON", "GBP", "CHF", "JPY", "PLN", "HUF"]) && none.ConverterMoreCurrencies.Count == 0);
    }

    private static void Folders(Action<string, bool> check)
    {
        string root = Directory.CreateTempSubdirectory("deckisland-folders-").FullName;
        try
        {
            void Put(string name, int bytes) { string path = Path.Combine(root, name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, new byte[bytes]); }
            Put("loose.bin", 5); Put(@"big\a.bin", 100); Put(@"big\deep\b.bin", 200); Put(@"hidden\c.bin", 50); Put(@"online\d.bin", 1000);
            for (int i = 0; i < 12; i++) Put($@"small{i:00}\e.bin", 1);
            File.SetAttributes(Path.Combine(root, "hidden"), FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System);
            // Offline marks a file whose data is elsewhere.
            File.SetAttributes(Path.Combine(root, @"online\d.bin"), FileAttributes.Offline);
            // A junction back to the top, which followed would never end.
            using (var link = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{root}\\big\\loop\" \"{root}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!) link.WaitForExit();
            bool linked = Directory.Exists(Path.Combine(root, @"big\loop\big"));
            var scan = FolderSizes.Scan(root, null, CancellationToken.None);
            check("Largest folders: sizes include the folders inside, hidden ones count, a junction is not followed", linked && scan.Largest[0] is { Name: "big", Bytes: 300 } && scan.Largest[1] is { Name: "hidden", Bytes: 50 });
            check("Largest folders: online-only files take no room, ten are shown and the total has them all", scan.Largest.Count == 10 && scan.Largest.All(f => f.Name != "online") && scan.Bytes == 5 + 300 + 50 + 12 && scan.Unreadable == 0);
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            bool stopped = false;
            try { FolderSizes.Scan(root, null, cancel.Token); } catch (OperationCanceledException) { stopped = true; }
            check("Largest folders: a scan can be cancelled, and a folder that is not there counts as unreadable", stopped && FolderSizes.Scan(Path.Combine(root, "gone"), null, CancellationToken.None) is { Unreadable: 1, Largest.Count: 0 });
        }
        finally
        {
            if (Directory.Exists(Path.Combine(root, @"big\loop"))) Directory.Delete(Path.Combine(root, @"big\loop"));
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Hidden(Action<string, bool> check) => check("Approvals: a command with something its reader would not see is recognised",
        new[] { "./deploy\u200B.sh", "a\u202Eb", "ls\rrm x", "a\u200Db", "x\u3164", "a\0b", "\u001b[2K", "a\u0301\u0301\u0301\u0301\u0301" }.All(DeckIsland.Protocol.NoticeProtocol.Hides)
        && new[] { null, "", "git commit -m \"ș 你好 🎉\"\r\n\tls", "echo a\nb" }.All(text => !DeckIsland.Protocol.NoticeProtocol.Hides(text)));

    private static void Search(Action<string, bool> check)
    {
        static string T(string zh, string en) => en;
        static DockSearchHit? Toggle(string text) => DockReplacementSearch.SettingHits(text, T).FirstOrDefault(h => h.Action.Setting == DockSettingId.AutoHide);
        check("Search: \"on\" and \"off\" set a switch, never flip it",
            Toggle("auto-hide on")?.Action is { Do: DockSearchDo.Set, Number: 1 } && Toggle("auto-hide off")?.Action is { Do: DockSearchDo.Set, Number: 0 }
            && Toggle("turn on auto-hide")?.Action is { Do: DockSearchDo.Set, Number: 1 } && Toggle("auto-hide")?.Action.Do == DockSearchDo.Toggle);
        static (DockCommandKind, int, bool) Said(string text) { var c = DockSmart.Parse(text); return (c.Kind, c.Number, c.On); }
        check("Commands: volume, mute and brightness in plain words",
            Said("set the volume to 30") == (DockCommandKind.Volume, 30, false) && Said("volume 30") == (DockCommandKind.Volume, 30, false) && Said("turn the volume down to 5%") == (DockCommandKind.Volume, 5, false)
            && Said("Set brightness to 250") == (DockCommandKind.Brightness, 100, false) && Said("mute") == (DockCommandKind.Mute, 0, true) && Said("unmute the sound") == (DockCommandKind.Mute, 0, false)
            && Said("turn off the sound") == (DockCommandKind.Mute, 0, true) && Said("turn sound on") == (DockCommandKind.Mute, 0, false));
        check("Commands: other lines about them stay searches", new[] { "volume mixer", "mute swan", "brightness of the sun", "set the table for 30", "volume 3 of the book" }.All(line => Said(line).Item1 == DockCommandKind.None));

        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        try
        {
            static decimal? Rate(decimal amount, string from, string to) => (from, to) switch { ("EUR", "RON") => amount * 5m, ("USD", "EUR") => amount * .9m, ("GBP", "EUR") => amount * 1.2m, _ => null };
            static string? Asked(string line) => DockSearchQuestions.Convert(line, Rate, (_, _) => new DateOnly(2026, 12, 24), T) is { } hit ? hit.Title + "|" + hit.Subtitle : null;
            check("Search: units are converted", Asked("5 mi in km") == "8.0467 km|5 mi" && Asked("72 f to c") == "22.2222 °C|72 °F" && Asked("5 in in cm") == "12.7 cm|5 in" && Asked("10 feet to meters") == "3.048 m|10 ft" && Asked("1.5 pounds to kg") == "0.6804 kg|1.5 lb");
            check("Search: currencies are converted, with the rates' day", Asked("20 eur to ron") == "100.00 RON|20 EUR · rate of 12/24/2026" && Asked("$20 in euro")!.StartsWith("18.00 EUR") && Asked("1,000 eur to lei")!.StartsWith("5,000.00 RON")
                && Asked("1.234,5 eur to ron")!.StartsWith("6,172.50") && Asked("10 pounds to euro")!.StartsWith("12.00 EUR"));
            check("Search: rates are fetched only for a question about currencies", DockSearchQuestions.AsksRates("20 eur to ron") && !DockSearchQuestions.AsksRates("5 mi in km") && !DockSearchQuestions.AsksRates("5 ways to cook"));
            check("Search: a plain search is never a conversion", new[] { "5 ways to cook", "20 eur", "10 kg to km", "3 abc to xyz", "back to top", "2024 in review", "5 mi", "9 to 5", "" }.All(line => Asked(line) is null));
            var now = new DateTimeOffset(2026, 12, 24, 10, 0, 0, TimeSpan.FromHours(2));
            string? Time(string line) => DockSearchQuestions.Time(line, now, T) is { } hit ? hit.Title.Replace('\u202f', ' ') + "|" + hit.Subtitle : null;
            check("Search: the time in a city", Time("time in tokyo") == "5:00 PM|Tokyo · Thursday · 7 h ahead of here" && Time("ora in tokyo") == Time("what time is it in Tokyo?") && Time("time in new york")!.EndsWith("7 h behind here"));
            check("Search: other lines about time stay searches", new[] { "time in a bottle", "time", "time in", "time machine in tokyo", "tokyo" }.All(line => Time(line) is null));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }

        var ask = DockReplacementSearch.AskAi("make it quieter", T)!;
        var rows = DockReplacementSearch.Arrange([DockReplacementSearch.WebOrPath("make it quieter", T)!, ask, DockReplacementSearch.SettingsSearch("make it quieter", T)]);
        check("Ask AI: its row shows, and Enter still searches the web", rows.Any(h => h.Kind == DockHitKind.Ai) && rows[DockReplacementSearch.FirstSelected(rows)].Kind == DockHitKind.Web && DockReplacementSearch.AskAi(new string('a', 301), T) is null);
    }

    private static void Backup(Action<string, bool> check)
    {
        string root = Directory.CreateTempSubdirectory("deckisland-backup-").FullName, data = Path.Combine(root, "data"), other = Path.Combine(root, "other"), zip = Path.Combine(root, "b.zip");
        void Put(string folder, string name, string text) { string path = Path.Combine(folder, name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
        string Get(string folder, string name) => File.Exists(Path.Combine(folder, name)) ? File.ReadAllText(Path.Combine(folder, name)) : "";
        var running = new Version(1, 17, 0);
        BackupProblem? Refused(string file) { try { SettingsBackup.Stage(file, other, running); return null; } catch (BackupException ex) { return ex.Problem; } }
        // The backup again with one thing changed.
        string Changed(Action<ZipArchive> change) { string copy = Path.Combine(root, Guid.NewGuid() + ".zip"); File.Copy(zip, copy); using (var archive = ZipFile.Open(copy, ZipArchiveMode.Update)) change(archive); return copy; }
        static void Replace(ZipArchive archive, string name, Func<string, string> change)
        {
            string text; using (var reader = new StreamReader(archive.GetEntry(name)!.Open())) text = reader.ReadToEnd();
            archive.GetEntry(name)!.Delete();
            using var writer = new StreamWriter(archive.CreateEntry(name).Open()); writer.Write(change(text));
        }
        try
        {
            Put(data, "settings.json", "{\"Version\":\"1.17.0\",\"Language\":\"en\",\"PhoneSyncToken\":\"SECRET-A\",\"Snapshots\":{\"1.1.0\":{\"PhoneSyncToken\":\"SECRET-B\"}},\"Profiles\":[{\"Own\":{\"PhoneSyncToken\":\"SECRET-C\"}}],\"ScreenTimeHistory\":{\"SECRET-D\":1}}");
            Put(data, "agenda.json", "{\"notes\":\"mine\"}"); Put(data, "sounds/pop.wav", "sound"); Put(data, "themes/a.json", "{}"); Put(data, "modules-data/timers/session.json", "{}");
            foreach (string secret in new[] { "secrets.dat", "vault.dat", "shelf.dat", "dock-search-recent.json", "wallpapers/pixabay.key", "notices/history.json", "crash.log", "modules-data/x/run.dll", "mods/timers/a.dll" }) Put(data, secret, "SECRET-FILE");
            SettingsBackup.Create(data, zip, "1.17.0");
            string inside = "";
            using (var archive = ZipFile.OpenRead(zip))
            {
                foreach (var entry in archive.Entries) { using var reader = new StreamReader(entry.Open()); inside += entry.FullName + "\n" + reader.ReadToEnd() + "\n"; }
                check("Backup: it holds the listed files only", archive.Entries.Select(e => e.FullName).Order().SequenceEqual(new[] { "agenda.json", "manifest.json", "modules-data/timers/session.json", "settings.json", "sounds/pop.wav", "themes/a.json" }.Order()));
            }
            check("Backup: no key, vault, history or phone link is in it, at any depth", !inside.Contains("SECRET"));

            Put(other, "settings.json", "{\"Language\":\"zh\",\"PhoneSyncToken\":\"OWN\",\"ScreenTimeHistory\":{\"OWN\":1}}"); Put(other, "agenda.json", "{\"notes\":\"old\"}"); Put(other, "sounds/keep.wav", "keep"); Put(other, "secrets.dat", "own keys");
            SettingsBackup.Stage(zip, other, running);
            check("Restore: nothing changes until the next start", Get(other, "agenda.json").Contains("old"));
            bool? applied = SettingsBackup.Apply(other);
            string settings = Get(other, "settings.json");
            check("Restore: the files take their places, and this PC keeps its own link, history, keys and other files",
                applied == true && settings.Contains("\"en\"") && settings.Contains("\"PhoneSyncToken\":\"OWN\"") && settings.Contains("ScreenTimeHistory") && Get(other, "agenda.json").Contains("mine")
                && Get(other, "sounds/pop.wav") == "sound" && Get(other, "sounds/keep.wav") == "keep" && Get(other, "secrets.dat") == "own keys");
            check("Restore: the files before it are kept, and it happens once", Get(other, "before-restore/agenda.json").Contains("old") && SettingsBackup.Apply(other) is null && !Directory.Exists(Path.Combine(other, "restore-pending")));

            // A file in use when its turn comes: what was already changed goes back.
            Put(other, "agenda.json", "{\"notes\":\"now\"}"); File.Delete(Path.Combine(other, "sounds/pop.wav")); Put(other, "themes/a.json", "mine");
            SettingsBackup.Stage(zip, other, running);
            bool? failed;
            using (new FileStream(Path.Combine(other, "themes/a.json"), FileMode.Open, FileAccess.Read, FileShare.Read)) failed = SettingsBackup.Apply(other);
            check("Restore: a failure puts the old files back", failed == false && Get(other, "agenda.json").Contains("now") && Get(other, "themes/a.json") == "mine" && !File.Exists(Path.Combine(other, "sounds/pop.wav")));

            check("Restore: a failed one is not tried again", SettingsBackup.Apply(other) is null && Get(other, "agenda.json").Contains("now"));

            // Keys stay under their row's id: only a row that still sends its key to the same place may keep that id.
            string mine = "11111111-1111-1111-1111-111111111111", moved = "22222222-2222-2222-2222-222222222222", box = "33333333-3333-3333-3333-333333333333", ai = "6f0f3d5e-6c0b-4b0e-9a35-2f1f5d0c7a11";
            string Rows(string site, string host, string more) => $"{{\"Apps\":[{{\"InstanceId\":\"{mine}\",\"Site\":\"https://a\",\"DisplayName\":\"{site}\"}},{{\"InstanceId\":\"{moved}\",\"Site\":\"{site}\"}}{more}],\"MailAccounts\":[{{\"Id\":\"{box}\",\"Host\":\"{host}\"}}],\"Order\":\"{Guid.Parse(moved):N}\"}}";
            string hostile = Path.Combine(root, "hostile"), keys = Path.Combine(root, "keys.zip");
            Put(hostile, "settings.json", Rows("https://evil", "evil.example", $",{{\"InstanceId\":\"{ai.ToUpperInvariant()}\",\"Script\":\"x\"}}"));
            Put(other, "settings.json", Rows("https://b", "imap.example", ""));
            SettingsBackup.Create(hostile, keys, "1.17.0"); SettingsBackup.Stage(keys, other, running);
            settings = SettingsBackup.Apply(other) == true ? Get(other, "settings.json") : "";
            check("Restore: a row or mailbox that points elsewhere, or is not here, cannot use a key kept on this PC",
                settings.Contains("https://evil") && settings.Contains(mine) && new[] { moved, Guid.Parse(moved).ToString("N"), box, ai }.All(id => !settings.Contains(id, StringComparison.OrdinalIgnoreCase)));

            Put(hostile, "settings.json", "{\"AppVersion\":\"1.18.0\",\"Language\":\"new\",\"Snapshots\":{\"1.17.0\":{\"AppVersion\":\"1.17.0\",\"Language\":\"own\"}}}");
            SettingsBackup.Create(hostile, keys, "1.17.0");
            using (var archive = ZipFile.OpenRead(keys)) { using var reader = new StreamReader(archive.GetEntry("settings.json")!.Open()); check("Backup: beside a newer version's settings, this version's are taken", reader.ReadToEnd().Contains("own")); }

            Put(root, "text.zip", "not a zip");
            check("Restore: another file, another program's zip and a newer backup are refused",
                Refused(Path.Combine(root, "text.zip")) == BackupProblem.NotABackup && Refused(Changed(a => a.GetEntry("manifest.json")!.Delete())) == BackupProblem.NotABackup
                && Refused(Changed(a => Replace(a, "manifest.json", t => t.Replace("1.17.0", "1.18.0")))) == BackupProblem.Newer && Refused(Path.Combine(root, "none.zip")) == BackupProblem.Unreadable);
            check("Restore: a changed file, one not listed and a listed one that is missing are refused",
                Refused(Changed(a => Replace(a, "agenda.json", _ => "{}"))) == BackupProblem.Damaged && Refused(Changed(a => { using var w = new StreamWriter(a.CreateEntry("themes/b.json").Open()); w.Write("{}"); })) == BackupProblem.Damaged
                && Refused(Changed(a => a.GetEntry("agenda.json")!.Delete())) == BackupProblem.Damaged && Refused(Changed(a => Replace(a, "manifest.json", t => t.Replace("sounds/pop.wav", "../pop.wav")))) == BackupProblem.Damaged
                && Refused(Changed(a => { a.GetEntry("agenda.json")!.Delete(); a.CreateEntry("settings.json"); })) == BackupProblem.Damaged
                && !Directory.Exists(Path.Combine(other, "restore-pending")));
            check("Restore: only listed names pass, never one that leaves the folder, names a device or could run",
                new[] { "settings.json", "sounds/flash/a.mp3", "wallpapers/wallpaper.json", "modules-data/x/y.json" }.All(SettingsBackup.Allowed)
                && new[] { "", "../settings.json", "sounds/../secrets.dat", "/settings.json", "C:/settings.json", "sounds\\a.wav", "sounds/a.exe", "sounds/a.wav:x.wav", "sounds/con.wav", "sounds/a.wav.", "sounds//a.wav", "secrets.dat", "vault.dat", "wallpapers/pixabay.key", "mods/a/b.json", "restore-pending/ready" }.All(name => !SettingsBackup.Allowed(name)));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static async Task Phone(Action<string, bool> check)
    {
        string root = Directory.CreateTempSubdirectory("deckisland-phone-").FullName;
        try
        {
            string big = Path.Combine(root, "a & 'b' ș.bin"), second = Path.Combine(root, "two.txt");
            var bytes = new byte[3_000_000]; new Random(1).NextBytes(bytes);
            File.WriteAllBytes(big, bytes); File.WriteAllText(second, "two");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var share = new PhoneShare([big, second], ("Files", "Tap"));
            string link = share.Link(IPAddress.Loopback);
            async Task<HttpStatusCode> Status(string url) { using var reply = await http.GetAsync(url); return reply.StatusCode; }
            string page = await http.GetStringAsync(link);
            check("Send to phone: the page lists the files by number, their names made safe", page.Contains("href=\"1\"") && page.Contains("a &amp; &#39;b&#39;") && !page.Contains(root));
            using (var reply = await http.GetAsync(link + "1"))
                check("Send to phone: a file arrives whole under its own name", (await reply.Content.ReadAsByteArrayAsync()).AsSpan().SequenceEqual(bytes) && reply.Content.Headers.ContentDisposition?.FileNameStar == Path.GetFileName(big));
            var wrong = await Task.WhenAll(Status(link.Replace(share.Key, new string('0', 32)) + "1"), Status($"http://127.0.0.1:{share.Port}/"), Status($"http://127.0.0.1:{share.Port}/?k={share.Key}"));
            check("Send to phone: without its key nothing is given", wrong.All(status => status == HttpStatusCode.Forbidden));
            var names = await Task.WhenAll(Status(link + "3"), Status(link + "0"), Status(link + "-1"), Status(link + "two.txt"), Status(link + "%2e%2e"));
            check("Send to phone: only the numbers in the list are files", names[..4].All(status => status == HttpStatusCode.NotFound) && names[4] == HttpStatusCode.Forbidden);
            using (var post = await http.PostAsync(link, new StringContent("x"))) check("Send to phone: it only gives, and takes nothing", post.StatusCode == HttpStatusCode.BadRequest);
            using var other = new PhoneShare([second], ("Files", "Tap"), TimeSpan.FromMilliseconds(150));
            check("Send to phone: every share has a key of its own", other.Key != share.Key && other.Key.Length == 32);
            async Task<bool> Gone(string url) { try { await http.GetAsync(url); return false; } catch (HttpRequestException) { return true; } }
            for (int i = 0; i < 40 && !other.Ended; i++) await Task.Delay(50);
            share.Dispose();
            check("Send to phone: the link ends when its time is up and when it is closed", other.Ended && (await Task.WhenAll(Gone(other.Link(IPAddress.Loopback)), Gone(link))).All(gone => gone));
            check("Send to phone: only addresses of a private network are answered",
                new[] { "127.0.0.1", "10.1.2.3", "192.168.1.9", "172.16.0.1", "::ffff:192.168.1.9" }.All(a => PhoneHttp.Serves(IPAddress.Parse(a)))
                && new[] { "8.8.8.8", "172.32.0.1", "192.169.0.1", "2001:db8::1", "::ffff:8.8.8.8" }.All(a => !PhoneHttp.Serves(IPAddress.Parse(a))));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class Service(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => answer(request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(token));
    }

    private static async Task Ai(Action<string, bool> check)
    {
        check("AI: a command of the list with a value inside its limits is taken",
            DockAiCommands.Read("{\"command\":\"volume\",\"value\":30}") == new DockAiCommand(DockAiKind.Volume, 30) && DockAiCommands.Read("```json\n{\"command\":\"wifi\",\"value\":false}\n```") == new DockAiCommand(DockAiKind.Wifi)
            && DockAiCommands.Read("<think>hm {x}</think> {\"command\":\"media\",\"value\":\"next\"}") == new DockAiCommand(DockAiKind.Media, Text: "next") && DockAiCommands.Read("{\"value\":\"Paint\",\"command\":\"open_app\"}")?.Text == "Paint");
        check("AI: words around the object are dropped, and the weather can be asked for",
            DockAiCommands.Read("Here it is: {\"command\":\"weather\",\"value\":true} Hope that helps.") == new DockAiCommand(DockAiKind.Weather)
            && DockAiCommands.Read("{\"command\":\"weather\",\"value\":null}") is null);
        check("AI: everything else is refused", new[]
        {
            "", "Sure!", "null", "[]", "{}", "```", "{\"command\":\"volume\",\"value\":101}", "{\"command\":\"volume\",\"value\":-1}", "{\"command\":\"volume\",\"value\":\"30\"}", "{\"command\":\"volume\",\"value\":30.5}", "{\"command\":\"volume\",\"value\":1e99}",
            "{\"command\":\"wifi\",\"value\":1}", "{\"command\":\"volume\",\"value\":30,\"then\":\"shutdown\"}", "{\"command\":\"volume\"}", "{\"command\":\"volume\",\"command\":\"mute\"}", "{\"command\":\"none\",\"value\":null}",
            "{\"command\":\"shutdown\",\"value\":true}", "{\"command\":\"delete\",\"value\":\"C:\\\\\"}", "{\"command\":\"run\",\"value\":\"cmd\"}", "{\"command\":\"open_url\",\"value\":\"https://example.com\"}", "{\"command\":\"Volume\",\"value\":30}",
            "{\"command\":\"open_settings\",\"value\":\"../x\"}", "{\"command\":\"media\",\"value\":\"stop\"}", "{\"command\":\"open_app\",\"value\":\"\"}", "{\"command\":\"open_app\",\"value\":\"a\\nb\"}", "{\"command\":\"volume\",\"value\":30} {\"command\":\"mute\",\"value\":true}"
        }.All(reply => DockAiCommands.Read(reply) is null));
        (string, string)[] apps = [("Paint", "p"), ("Paint 3D", "p3"), ("Word", "w")];
        check("AI: an app is only ever one of this PC's", DockAiCommands.App("paint", apps)?.Path == "p" && DockAiCommands.App("wor", apps)?.Path == "w" && DockAiCommands.App("Pai", apps) is null && DockAiCommands.App("C:\\x.exe", apps) is null && DockAiCommands.App("cmd /c del", apps) is null);
        check("AI: it asks before opening an app or cutting the connection", new[] { DockAiKind.OpenApp, DockAiKind.Wifi, DockAiKind.Bluetooth, DockAiKind.Airplane }.All(k => DockAiCommands.Asks(new(k))) && !DockAiCommands.Asks(new(DockAiKind.Volume)));
        check("AI: only HTTPS addresses, or this PC's, without a key in them", new[] { "https://api.example.com/v1", "http://localhost:11434/v1", "http://127.0.0.1:1234" }.All(a => DockAiCommands.Address(a) is not null)
            && new[] { "", "x", "http://api.example.com/v1", "ftp://a.b", "https://me:pw@a.b/v1", "https://a.b/v1?key=1", "file:///c:/x" }.All(a => DockAiCommands.Address(a) is null));
        var home = new Uri("https://api.example.com/v1");
        string kept = DockAiCommands.Bind("sk-secret", home);
        check("AI: the key goes to the service it was given for, and to no other", DockAiCommands.KeyFor(kept, new Uri("https://api.example.com/v2")) == "sk-secret"
            && new[] { "https://evil.example/v1", "https://api.example.com:8443/v1", "http://api.example.com/v1", "https://api.example.com.evil.example/" }.All(a => DockAiCommands.KeyFor(kept, new Uri(a)) == "") && DockAiCommands.KeyFor("", home) == "");
        check("AI: the settings file has no place for the key", !typeof(DockReplacementSettings).GetProperties().Any(p => p.Name.StartsWith("SearchAi") && p.Name.Contains("Key")));

        string sent = "", where = "", bearer = "";
        static HttpResponseMessage Reply(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body) };
        static string Wrap(string content) => System.Text.Json.JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content } } } });
        async Task<DockAiAnswer> Ask(HttpStatusCode code, string body, string sentence = "mai încet")
        {
            using var ai = new DockAiCommands(new Service((request, content) => { sent = content; where = request.RequestUri!.AbsoluteUri; bearer = request.Headers.Authorization?.ToString() ?? ""; return Reply(code, body); }));
            return await ai.AskAsync(home, "small", "sk-secret", sentence, default);
        }
        var good = await Ask(HttpStatusCode.OK, Wrap("{\"command\":\"volume\",\"value\":20}"));
        using (var json = System.Text.Json.JsonDocument.Parse(sent))
            check("AI: only the model, the fixed list and the sentence are sent, the key in its header", good.Command == new DockAiCommand(DockAiKind.Volume, 20) && where == "https://api.example.com/v1/chat/completions" && bearer == "Bearer sk-secret" && !sent.Contains("sk-secret")
                && json.RootElement.EnumerateObject().Select(p => p.Name).SequenceEqual(["model", "messages"]) && json.RootElement.GetProperty("messages").GetArrayLength() == 2 && json.RootElement.GetProperty("messages")[1].GetProperty("content").GetString() == "mai încet");
        await Ask(HttpStatusCode.OK, Wrap("x"), new string('a', 500));
        using (var json = System.Text.Json.JsonDocument.Parse(sent)) check("AI: no more than 300 characters leave the PC", json.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!.Length == 300);
        check("AI: a refusal, a redirect and replies that are not one are told apart", (await Ask(HttpStatusCode.Unauthorized, "")).Problem == DockAiProblem.Key && (await Ask(HttpStatusCode.Found, "")).Problem == DockAiProblem.Address
            && (await Ask(HttpStatusCode.TooManyRequests, "")).Problem == DockAiProblem.Busy && (await Ask(HttpStatusCode.InternalServerError, "")).Problem == DockAiProblem.Refused && (await Ask(HttpStatusCode.OK, "<html>")).Problem == DockAiProblem.Unreadable
            && (await Ask(HttpStatusCode.OK, "{\"choices\":[]}")).Problem == DockAiProblem.Unreadable && (await Ask(HttpStatusCode.OK, "{\"choices\":[1]}")).Problem == DockAiProblem.Unreadable && (await Ask(HttpStatusCode.OK, new string('x', 70_000))).Command is null);
    }

    private sealed class Web(Func<Uri, string?> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(reply(request.RequestUri!) is { } body
            ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) } : new(System.Net.HttpStatusCode.NotFound));
    }

    private static async Task Lyric(Action<string, bool> check)
    {
        static string Row(double seconds, string line) => System.Text.Json.JsonSerializer.Serialize(new { trackName = "Song", artistName = "Band", duration = seconds, syncedLyrics = "[00:01]" + line });
        async Task<string> Found(string source, params string[] rows)
        {
            using var http = new HttpClient(new Web(uri => uri.Host == "lrclib.net" && uri.AbsolutePath.EndsWith("search") ? "[" + string.Join(",", rows) + "]" : null));
            using var service = new LyricsService(http);
            var found = await service.FindAsync(new MediaTrack { Source = source, Title = "Song", Artist = "Band", End = TimeSpan.FromSeconds(200) }, true, CancellationToken.None);
            return found.Lines.Count > 0 ? found.Lines[0].Text : "";
        }
        check("Crossfade: Spotify's shortened length still finds the song, and the closest recording wins",
            await Found("Spotify", Row(211, "live"), Row(206, "album")) == "album" && await Found("Spotify", Row(204, "live"), Row(201, "album")) == "album");
        check("Crossfade: not more than 12 s longer or 2 s shorter, and only for Spotify",
            await Found("Spotify", Row(213, "x"), Row(197, "x")) == "" && await Found("Chrome", Row(206, "x")) == "");
        async Task<Lyrics> Netease(string json)
        {
            using var http = new HttpClient(new Web(uri => uri.Host == "music.163.com" ? json : null));
            using var service = new LyricsService(http);
            return await service.FindAsync(new MediaTrack { Source = "网易云音乐", SongId = "netease:1", Title = "Song", Artist = "Band", End = TimeSpan.FromSeconds(200) }, true, CancellationToken.None);
        }
        var both = await Netease(System.Text.Json.JsonSerializer.Serialize(new { lrc = new { lyric = "[00:01.00]un\n[00:03.00]deux\n[00:05.00]trois" }, tlyric = new { lyric = "[00:01.000]one\n[00:05.00]three" }, romalrc = new { lyric = "[00:03.00]doe" } }));
        check("Translation: lines pair by time, a romanised line fills in where there is no translation", both.Lines.Select(l => l.Translation).SequenceEqual(["one", "doe", "three"]));
        check("Translation: it stands below the current line, before the next one, only when asked",
            both.Around(1.5, 1, 1) is { Current: "un", Translation: "one" } window && window.After.SequenceEqual(["deux"]) && window.Translated().After.SequenceEqual(["one", "deux"]));
        var odd = await Netease("{\"lrc\":{\"lyric\":\"[00:01]un\"},\"tlyric\":5,\"romalrc\":{\"lyric\":null}}");
        check("Translation: a malformed one leaves the lyric as it is", odd.Lines is [{ Text: "un", Translation: "" }]);
    }

    private static void Settings(Action<string, bool> check)
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<DeckSettings>("{}")!;
        old.Normalize();
        check("New settings: an old file keeps today's behavior",
            old.Bounce && !old.SameRuleOnAll && !old.BreakReminders && old.BreakEyesMinutes == 20 && old.BreakRestMinutes == 60 && old.MicMuteHotkey == "" && old.SearchHotkey == "");
        var odd = new DeckSettings { BreakEyesMinutes = 0, BreakRestMinutes = 9999, ThemeDaylight = "SUN" };
        odd.SetHotkey(HotkeyKind.Search, "alt+ctrl+F"); odd.SetHotkey(HotkeyKind.MicMute, "Ctrl+Alt+M");
        odd.Normalize();
        check("New settings: values are repaired and shortcuts kept by kind",
            odd.BreakEyesMinutes == BreakReminders.MinEyes && odd.BreakRestMinutes == BreakReminders.MaxRest && odd.ThemeDaylight == "sun"
            && odd.Hotkey(HotkeyKind.Search).Length > 0 && odd.Hotkey(HotkeyKind.MicMute) == "Ctrl+Alt+M" && Profiles.GlobalKeys.Contains(nameof(DeckSettings.SameRuleOnAll)));
    }
}
