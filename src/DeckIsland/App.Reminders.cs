using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace DeckIsland;

public partial class App
{
    internal event Action? RemindersChanged;
    internal IEnumerable<Reminder> OrderedReminders => Agenda.Book.Events
        .Select(ProjectReminder).OfType<Reminder>().OrderBy(item => item.Due);

    private static Reminder? ProjectReminder(AgendaEvent item)
    {
        if (item.RemindAt is not { } at || !Guid.TryParseExact(item.Id.Split(':')[^1], "N", out var id)) return null;
        var repeat = item.Repeat switch
        {
            AgendaRepeat.Daily => ReminderRepeat.Daily,
            AgendaRepeat.Weekdays => ReminderRepeat.Weekdays,
            AgendaRepeat.Weekly => ReminderRepeat.Weekly,
            _ => ReminderRepeat.Once
        };
        var due = Reminder.AtLocal(at, TimeZoneInfo.Local);
        var reminder = new Reminder(id, item.Title, due, due, repeat);
        return repeat != ReminderRepeat.Once && due < DateTimeOffset.Now
            ? reminder.Complete(DateTimeOffset.Now, TimeZoneInfo.Local) : reminder;
    }

    internal void AddReminder(Reminder reminder)
    {
        var settings = new DeckSettings { Reminders = [reminder] };
        if (AgendaMigration.ImportLegacy(new AgendaData(), settings, DateTime.Now, TimeZoneInfo.Local) is { } data)
            Agenda.Book.Import(data);
    }

    internal void AnswerReminder(Guid id, bool snooze)
    {
        var item = Agenda.Book.Events.FirstOrDefault(entry => ProjectReminder(entry)?.Id == id);
        if (item is null || ProjectReminder(item) is not { } reminder) return;
        if (!snooze && item.Repeat == AgendaRepeat.None) { Agenda.Book.RemoveEvent(item.Id); return; }
        var notice = Notices.Hub.Notices.FirstOrDefault(n => AgendaReminders.Parse(n.InstanceKey)?.Id == item.Id);
        if (notice is not null)
        {
            if (snooze) Agenda.Snooze(notice, TimeSpan.FromMinutes(10));
            else { Notices.Hub.MarkViewed(notice.Id); Notices.Withdraw(notice.Id); }
        }
    }

    private void AgendaRemindersChanged() => RemindersChanged?.Invoke();

}
