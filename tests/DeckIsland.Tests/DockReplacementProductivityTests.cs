using DeckIsland.Core;
using P = DeckIsland.Core.DockReplacementProductivity;

internal static class DockReplacementProductivityTests
{
    public static void Run(Action<string, bool> check)
    {
        var d = new DateTime(2026, 6, 1);
        (DateTime?, DateTime?)[] days = [(d.AddHours(6), d.AddHours(20)), (d.AddDays(1).AddHours(6), d.AddDays(1).AddHours(20))];
        check("Dock productivity: the sun before it rises", P.SunNow(days, d.AddHours(5)) is { Share: null } s0 && s0.Rise == d.AddHours(6));
        check("Dock productivity: the sun halfway", P.SunNow(days, d.AddHours(13))?.Share == 0.5);
        check("Dock productivity: after sunset, tomorrow's", P.SunNow(days, d.AddHours(21)) is { Share: null } s1 && s1.Rise == d.AddDays(1).AddHours(6));
        check("Dock productivity: polar night and midnight sun", P.SunNow([(d, d), (d.AddDays(1), d.AddDays(1))], d.AddHours(3)) is null
            && P.SunNow([(d, d.AddDays(1))], d.AddHours(3)) is null);
        var (x, y) = P.SunPoint(0.5, 14, 13.5, 11);
        check("Dock productivity: the sun's point", Math.Abs(x - 14) < 1e-9 && Math.Abs(y - 2.5) < 1e-9 && P.SunPoint(0, 14, 13.5, 11).X == 3);
        check("Dock productivity: time left", P.LeftMinutes(TimeSpan.FromSeconds(10)) == "0:01" && P.LeftMinutes(TimeSpan.FromMinutes(65)) == "1:05"
            && P.LeftMinutes(TimeSpan.FromMinutes(-3)) == "0:00");
        check("Dock productivity: next event", P.EventCaption(d, " Standup ", "14:30") == "14:30 Standup");
        check("Dock productivity: to-do share", P.TodoShare(1, 4) == 0.25 && P.TodoShare(0, 0) == 0 && P.TodoShare(5, 4) == 1);
        check("Dock productivity: note line", P.NoteLine("\n  # Groceries\n- milk") == "Groceries" && P.NoteLine("  \n") == "" && P.NoteLine(null) == "");
    }
}
