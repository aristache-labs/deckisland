using DeckIsland.Core;

internal static class IslandRoomTests
{
    public static void Run(Action<string, bool> check)
    {
        // Windows and the island in turn: the strip shrinks the work area, the island is placed from it, and asks again.
        (int Strip, double Work) Settle(double bottom, double others, int passes)
        {
            int strip = 0; double work = others;
            for (int i = 0; i < passes; i++) { strip = IslandRoom.Strip(bottom, IslandRoom.Others(work, strip)); work = others + strip; }
            return (strip, work);
        }
        check("Island room: the strip ends at the island and stays there", Settle(47.5, 0, 1) == (48, 48) && Settle(47.5, 0, 50) == (48, 48));
        check("Island room: beside another bar only the rest is kept", Settle(60, 48, 1) == (12, 60) && Settle(60, 48, 50) == (12, 60) && Settle(40, 48, 5) == (0, 48));
        check("Island room: a work area not yet up to date does no harm", IslandRoom.Others(20, 48) == 0);
        check("Island room: a rounding error adds no pixel", IslandRoom.Strip(48.0000001, 0) == 48);
        check("Island room: none for a capsule far down", IslandRoom.Fits(60, 1080) && !IslandRoom.Fits(600, 1080) && !IslandRoom.Fits(0, 1080));

        var settings = new DeckSettings { Maximized = WindowBehavior.Line, Borderless = WindowBehavior.Hide, FullscreenRules = [new() { Name = "own.exe", Maximized = WindowBehavior.Hide }] };
        check("Island room: off by default", !settings.KeepIslandRoom);
        check("Island room: the island keeps its style over maximized windows only", settings.Behavior(ScreenContext.Maximized, roomKept: true) == WindowBehavior.Normal && settings.Behavior(ScreenContext.Maximized) == WindowBehavior.Line
            && settings.Behavior(ScreenContext.Borderless, roomKept: true) == WindowBehavior.Hide && settings.Behavior(ScreenContext.BackgroundFullscreen, backgroundKind: ScreenContext.Maximized, roomKept: true) == WindowBehavior.Normal);
        check("Island room: an app's own rule still holds", settings.Behavior(ScreenContext.Maximized, "own.exe", "", roomKept: true) == WindowBehavior.Hide);
    }
}
