using System.Text.Json.Nodes;

namespace DeckIsland.Core.Agenda;

public static class AgendaMigration
{
    private const string Marker = "deckIslandLegacyMigrated";

    // The marker is saved in the same atomic write as the imported data.
    public static AgendaData? ImportLegacy(AgendaData current, DeckSettings settings, DateTime now, TimeZoneInfo zone)
    {
        if (current.Extra?[Marker] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue<bool>(out var done) && done) return null;

        var created = AgendaTime.Minute(now);
        var today = DateOnly.FromDateTime(created);
        var legacy = new AgendaData();
        foreach (var item in LocalCalendarEvent.Normalize(settings.LocalCalendarEvents))
        {
            var start = AgendaTime.Minute(item.Day.ToDateTime(item.Time));
            legacy.Events.Add(new()
            {
                Id = $"legacy-calendar:{item.Id:N}", Title = item.Title, Created = created,
                Start = start, End = start.AddMinutes(AgendaCalendar.DefaultEventLength)
            });
        }
        foreach (var reminder in Reminder.Normalize(settings.Reminders))
        {
            var due = AgendaTime.Minute(TimeZoneInfo.ConvertTime(reminder.Due, zone).DateTime);
            var scheduled = AgendaTime.Minute(TimeZoneInfo.ConvertTime(reminder.Scheduled, zone).DateTime);
            var repeat = reminder.Repeat switch
            {
                ReminderRepeat.Daily => AgendaRepeat.Daily,
                ReminderRepeat.Weekdays => AgendaRepeat.Weekdays,
                ReminderRepeat.Weekly => AgendaRepeat.Weekly,
                _ => AgendaRepeat.None
            };
            string id = $"legacy-reminder:{reminder.Id:N}";
            var series = ReminderEvent(id, reminder.Title, due, created, repeat);
            bool offSchedule = due.TimeOfDay != scheduled.TimeOfDay
                || repeat == AgendaRepeat.Weekly && due.DayOfWeek != scheduled.DayOfWeek
                || repeat == AgendaRepeat.Weekdays && due > scheduled && due.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            if (repeat != AgendaRepeat.None && offSchedule && reminder.Complete(reminder.Due, zone) is { } next)
            {
                legacy.Events.Add(ReminderEvent(id + ":snooze", reminder.Title, due, created, AgendaRepeat.None));
                series = ReminderEvent(id, reminder.Title, AgendaTime.Minute(TimeZoneInfo.ConvertTime(next.Due, zone).DateTime), created, repeat);
            }
            legacy.Events.Add(series);
        }
        foreach (var item in Todos.Normalize(settings.TodoItems))
            legacy.Todos.Add(new() { Id = $"legacy-todo:{item.Id:N}", Text = item.Text, Day = today, Done = item.Done, Created = created });
        if (!string.IsNullOrWhiteSpace(settings.NoteText)) legacy.Notes.Add(today, settings.NoteText);

        var book = new AgendaBook(current);
        book.Import(legacy);
        var result = book.Snapshot();
        var extra = result.Extra?.DeepClone().AsObject() ?? [];
        extra[Marker] = true;
        return new() { Events = result.Events, Todos = result.Todos, Notes = result.Notes, RemindedTo = result.RemindedTo, Extra = extra };
    }

    private static AgendaEvent ReminderEvent(string id, string title, DateTime start, DateTime created, AgendaRepeat repeat)
        => new() { Id = id, Title = title, Start = start, End = start.AddMinutes(AgendaCalendar.DefaultEventLength), Created = created, Remind = 0, Repeat = repeat };
}
