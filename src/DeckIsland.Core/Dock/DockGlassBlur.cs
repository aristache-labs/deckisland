namespace DeckIsland.Core;

// The frost of the taskbar's glass: a box blur run twice (close to a Gaussian) and richer colours, after DeskBox's
// (MIT, github.com/revival0503/DeskBox). Keeps its buffer, so a frame of the same size allocates nothing.
public sealed class DockGlassBlur
{
    private const double Richer = 1.22;
    private byte[] _between = [];

    /// <summary>The blur's radius in DIPs for a Frost setting in percent.</summary>
    public static double Radius(int frost) => Math.Clamp(frost, 0, 200) * .10;

    /// <summary>Blurs a BGR32 picture into another of the same size; the source is left as it is.</summary>
    public void Run(byte[] source, byte[] target, int width, int height, double radius)
    {
        int length = width * height * 4;
        if (_between.Length != length) _between = new byte[length];
        if (radius < .1) Array.Copy(source, target, length);
        else
        {
            Pass(source, _between, height, width, width * 4, 4, radius);
            Pass(_between, target, height, width, width * 4, 4, radius);
            Pass(target, _between, width, height, 4, width * 4, radius);
            Pass(_between, target, width, height, 4, width * 4, radius);
        }
        for (int i = 0; i < length; i += 4)
        {
            double light = .114 * target[i] + .587 * target[i + 1] + .299 * target[i + 2];
            for (int c = i; c < i + 3; c++) target[c] = (byte)Math.Clamp(light + (target[c] - light) * Richer + .5, 0, 255);
        }
    }

    // One direction: each pixel becomes the mean of those within the radius; the outermost two count by the radius's fraction,
    // so the Frost slider moves smoothly. The picture's last pixel goes on past its edge.
    private static void Pass(byte[] from, byte[] to, int lines, int length, int lineStep, int pixelStep, double radius)
    {
        int whole = (int)radius, last = length - 1;
        double part = radius - whole, scale = 1 / (1 + 2 * radius);
        for (int line = 0; line < lines; line++)
        for (int c = 0; c < 3; c++)
        {
            int start = line * lineStep + c, sum = 0;
            for (int i = -whole; i <= whole; i++) sum += from[start + Math.Clamp(i, 0, last) * pixelStep];
            for (int i = 0; i < length; i++)
            {
                int before = from[start + Math.Max(i - whole - 1, 0) * pixelStep], after = from[start + Math.Min(i + whole + 1, last) * pixelStep];
                to[start + i * pixelStep] = (byte)((sum + part * (before + after)) * scale + .5);
                sum += after - from[start + Math.Max(i - whole, 0) * pixelStep];
            }
        }
    }
}
