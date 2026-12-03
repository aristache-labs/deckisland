using DeckIsland.Core;
using DeckIsland.Core.Agenda;

internal static class AgendaMigrationTests
{
    public static void Run(Action<string, bool> check)
    {
        var now = new DateTime(2026, 12, 3, 10, 0, 0);
        var today = DateOnly.FromDateTime(now);
        var zone = TimeZoneInfo.CreateCustomTimeZone("Migration test", TimeSpan.FromHours(2), "Test", "Test");
        var scheduled = new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.FromHours(2));
        var settings = new DeckSettings
        {
            LocalCalendarEvents = [new(Guid.NewGuid(), today, new TimeOnly(11, 0), "Local meeting")],
            TodoItems = [new(Guid.NewGuid(), "Open task", false), new(Guid.NewGuid(), "Done task", true)],
            NoteText = "Legacy note",
            Reminders =
            [
                new(Guid.NewGuid(), "Daily", scheduled, scheduled, ReminderRepeat.Daily),
                new(Guid.NewGuid(), "Weekdays", scheduled, scheduled, ReminderRepeat.Weekdays),
                new(Guid.NewGuid(), "Weekly snoozed", scheduled.AddMinutes(10), scheduled, ReminderRepeat.Weekly),
                new(Guid.NewGuid(), "Once", scheduled, scheduled, ReminderRepeat.Once)
            ]
        };
        var original = new AgendaData { Notes = { [today] = "Existing note" }, RemindedTo = now };
        var imported = AgendaMigration.ImportLegacy(original, settings, now, zone)!;
        check("Agenda migration: a local meeting keeps its day and wall time",
            imported.Events.Single(item => item.Title == "Local meeting") is { Start.Hour: 11, Start.Kind: DateTimeKind.Unspecified, Remind: null });
        check("Agenda migration: reminders keep their repeat and reminder time",
            imported.Events.Single(item => item.Title == "Daily") is { Repeat: AgendaRepeat.Daily, Remind: 0 }
            && imported.Events.Single(item => item.Title == "Weekdays") is { Repeat: AgendaRepeat.Weekdays, Remind: 0 }
            && imported.Events.Single(item => item.Title == "Once") is { Repeat: AgendaRepeat.None, Remind: 0 });
        var weekly = imported.Events.Where(item => item.Title == "Weekly snoozed").ToArray();
        check("Agenda migration: a snoozed weekly reminder keeps its pending time and resumes its original clock",
            weekly.Any(item => item.Repeat == AgendaRepeat.None && item.Start == now.Date.AddHours(14).AddMinutes(10))
            && weekly.Any(item => item.Repeat == AgendaRepeat.Weekly && item.Start == now.Date.AddDays(7).AddHours(14)));
        check("Agenda migration: tasks keep their state and today's existing note survives the merge",
            imported.Todos.Count == 2 && imported.Todos.All(item => item.Day == today) && imported.Todos[1].Done
            && imported.Notes[today].Contains("Existing note") && imported.Notes[today].Contains("Legacy note"));
        var home = Directory.CreateTempSubdirectory("deckisland-agenda-");
        try
        {
            var store = new AgendaStore(home.FullName);
            store.Write(imported);
            var reopened = store.Read(now);
            check("Agenda migration: the marker persists with the same data in agenda.json",
                reopened.State == AgendaReadState.Loaded && reopened.Data.Events.Count == imported.Events.Count
                && reopened.Data.RemindedTo == now && AgendaMigration.ImportLegacy(reopened.Data, settings, now.AddDays(1), zone) is null);
        }
        finally { home.Delete(recursive: true); }

        var source = new CalendarSource { Name = "Work", Color = "#3196DA" };
        const string join = "https://teams.microsoft.com/l/meetup-join/test";
        CalendarEvent[] occurrences =
        [
            new("all-day", source.Id, "Offsite", today.ToDateTime(TimeOnly.MinValue), today.AddDays(1).ToDateTime(TimeOnly.MinValue), true, "", join),
            settings.LocalCalendarEvents[0].ToCalendarEvent()
        ];
        var subscription = AgendaSubscription.From(occurrences, [source]).Single();
        check("Agenda subscriptions: a one-day ICS occurrence stays on one day and keeps its source color and Teams link",
            subscription.Event.AllDay && subscription.Event.FirstDay == today && subscription.Event.LastDay == today
            && subscription.Event.Remind is null && subscription.Color == source.Color && subscription.MeetingLink == join);
    }
}
