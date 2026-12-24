namespace DeckIsland.Core;

// The strip at the top of the screen that Windows keeps free for the island (DeckSettings.KeepIslandRoom), in device pixels. The
// island lays itself out from the work area, which its own strip makes smaller: everything here is worked out from the work area as it
// is without that strip, so that placing the island never moves the strip that moves the island.
public static class IslandRoom
{
    /// <summary>A capsule hung lower than this part of the screen gets no room: the windows would lose too much.</summary>
    private const double Deepest = .25;

    /// <summary>What others keep at the top of the screen (a taskbar), from what the work area starts at now and the island's own strip in it.</summary>
    // The work area follows a new strip a moment later: until then the difference may fall below nothing.
    public static double Others(double workTop, double strip) => Math.Max(0, workTop - strip);

    /// <summary>Whether room is kept for an island that reaches this far down.</summary>
    public static bool Fits(double islandBottom, double screenHeight) => islandBottom > 0 && islandBottom <= screenHeight * Deepest;

    /// <summary>The strip to ask for: down to the island's lower edge, less what others keep already.</summary>
    public static int Strip(double islandBottom, double others) => Math.Max(0, (int)Math.Ceiling(islandBottom - others - .01));
}
