namespace DeckIsland.Core;

// A rectangle in device pixels, edges as Win32 gives them.
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

// Where DeckIsland Dock goes on a screen: the strip is the band the shell reserves for it (the AppBar).
public static class DockGeometry
{
    // The strip on the edge of a screen, the screen's own rectangle in device pixels.
    public static PixelRect Strip(PixelRect screen, DockEdge edge, int stripHeight) => edge == DockEdge.Top
        ? screen with { Bottom = screen.Top + stripHeight }
        : screen with { Top = screen.Bottom - stripHeight };

    // The strip the shell grants may differ from the one asked for; the dock keeps its own height on the granted edge.
    public static PixelRect KeepHeight(PixelRect granted, DockEdge edge, int stripHeight) => Strip(granted, edge, stripHeight);
}
