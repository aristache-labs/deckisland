using System.Windows.Threading;
using DeckIsland.Core;
using Windows.UI.ViewManagement;

namespace DeckIsland;

// Windows' text size, followed while DeckIsland runs. At 100 % everything is drawn as without it.
internal static class TextScale
{
    // Kept: the notice stops coming once the object is collected.
    private static UISettings? _windows;

    /// <summary>The factor Windows' text size gives, 1 to 2.25.</summary>
    public static double Factor { get; private set; } = 1;

    public static void Follow(Dispatcher dispatcher, Action changed)
    {
        try
        {
            _windows = new UISettings();
            Factor = TextScales.Fit(_windows.TextScaleFactor);
            // Raised on a thread of its own.
            _windows.TextScaleFactorChanged += (settings, _) =>
            {
                double factor = TextScales.Fit(settings.TextScaleFactor);
                if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => { if (Use(factor)) changed(); });
            };
        }
        // A Windows without the setting's interface: the text stays at 100 %.
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or TypeLoadException or InvalidCastException) { _windows = null; }
    }

    /// <summary>Takes a factor; false when it is the one in use.</summary>
    internal static bool Use(double factor)
    {
        if (factor == Factor) return false;
        Factor = factor;
        return true;
    }
}
