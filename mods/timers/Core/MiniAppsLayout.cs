// Ported from BrimDeck (MoFeng2223/BrimDeck), renamed for DeckIsland.
namespace DeckIsland.Timers;

// Uses the content area beneath the shared panel header: one card holding the dial on the left and a column
// (header, content, controls) on the right. Size steps change the arrangement; ordinary ticks never resize anything.
public sealed record MiniAppsLayout(double Width, double Height, double Tabs, double Gap, double Pad, double Ring, double DetailWidth, double DetailHeight)
{
    public const double SlimRow = 28, Header = 26, RowGap = 10;
    // Too short for a dial worth reading: one row with a mini dial, the time, the phase and the controls.
    public bool Slim => Ring < 96;
    public double Controls => Slim ? SlimRow : Math.Clamp(Ring * .24, 40, 50);
    // Height left for the mode's content between the header and the controls (slim: below the row).
    public double Content => Math.Max(0, Slim ? DetailHeight - SlimRow - Gap : DetailHeight - Header - Controls - 2 * RowGap);
    public bool LapHeader => !Slim && Content >= 64;
    public int LapRows => Math.Clamp((int)((Content - (LapHeader ? 20 : 0)) / 22), 1, 10);
    public double TimeSize => Slim ? 18 : Math.Round(Math.Clamp(Ring * .21, 20, 54));
    public static MiniAppsLayout For(double width, double height)
    {
        width = double.IsFinite(width) ? Math.Max(360, width) : 480;
        height = double.IsFinite(height) ? Math.Max(90, height) : 266;
        double tabs = height < 126 ? 24 : 28, gap = height < 170 ? 6 : 10;
        double body = height - tabs - gap;
        double pad = body < 130 ? 8 : 14;
        double ring = Math.Min(body - 2 * pad, Math.Clamp(width * .32, 0, 240));
        if (ring < 96) return new(width, height, tabs, gap, pad, 24, width - 2 * pad, body - 2 * pad);
        return new(width, height, tabs, gap, pad, ring, width - 2 * pad - ring - 20, body - 2 * pad);
    }
    public static int PageCount(int count, int rows) => Math.Max(1, (Math.Max(0, count) + Math.Max(1, rows) - 1) / Math.Max(1, rows));
}
