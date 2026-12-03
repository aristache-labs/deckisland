namespace DeckIsland.Core.Agenda;

// A subscribed occurrence is kept outside the editable book and retains its calendar identity and join link.
public sealed record AgendaSubscription(AgendaEvent Event, Guid CalendarId, string CalendarName, string Color, string? MeetingLink)
{
    public static IEnumerable<AgendaSubscription> From(IEnumerable<CalendarEvent> occurrences, IEnumerable<CalendarSource> calendars)
    {
        var sources = calendars.ToDictionary(calendar => calendar.Id);
        foreach (var item in occurrences)
        {
            if (item.Source == Guid.Empty || !sources.TryGetValue(item.Source, out var calendar)) continue;
            var start = AgendaTime.Minute(item.AllDay ? item.Start.Date : item.Start);
            var end = AgendaTime.Minute(item.AllDay ? item.End.Date : item.End);
            if (item.AllDay && end > start) end = end.AddDays(-1);
            if (!item.AllDay && end <= start) end = start.AddMinutes(1);
            yield return new(new()
            {
                Id = $"ics:{item.Source:N}:{item.Id}", Title = item.Title, Start = start, End = end,
                AllDay = item.AllDay, Detail = item.Location
            }, item.Source, calendar.Name, calendar.Color, item.MeetingLink);
        }
    }
}
