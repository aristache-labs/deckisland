using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

/// <summary>A panel whose edges can be dragged. Sizes are of the whole panel, in DIPs; <paramref name="Build"/> gets the room inside it.</summary>
/// <param name="Taller">Its height can be changed too.</param>
/// <param name="Stretches">The page lays itself out in any size: it is not built again after a drag, which would drop what is being typed.</param>
internal sealed record DockPanelResize((double W, double H) Own, (double W, double H) Least, Func<(double W, double H), FrameworkElement> Build, bool Taller = true, bool Stretches = false)
{
    public const double Chrome = 2 * DockReplacementPanels.Pad + 2;
    public static DockPanelResize Inside((double W, double H) own, (double W, double H) least, Func<(double W, double H), FrameworkElement> build, bool taller = true, bool stretches = false) =>
        new((own.W + Chrome, own.H + Chrome), (least.W + Chrome, least.H + Chrome), build, taller, stretches);
}

// The grips in the panel's padding: left, right and the edge away from the bar. A bar shows in the middle of the edge under the pointer.
internal enum DockPanelGrip { Left, Right, Far }

internal static class DockPanelGrips
{
    public static IEnumerable<FrameworkElement> Make(bool barOnTop, bool taller, Brush ink, Action<DockPanelGrip, MouseButtonEventArgs, FrameworkElement> press)
    {
        const double pad = DockReplacementPanels.Pad;
        foreach (var side in taller ? new[] { DockPanelGrip.Left, DockPanelGrip.Right, DockPanelGrip.Far } : [DockPanelGrip.Left, DockPanelGrip.Right])
        {
            bool far = side == DockPanelGrip.Far;
            var mark = new Border
            {
                Width = far ? 36 : 4, Height = far ? 4 : 36, CornerRadius = new CornerRadius(2), Background = ink, Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            var grip = new Border
            {
                Background = Brushes.Transparent, Child = mark, Cursor = far ? Cursors.SizeNS : Cursors.SizeWE,
                ToolTip = Loc.T("拖动调整大小，双击恢复默认", "Drag to resize, double-click for the default size"),
                Width = far ? double.NaN : pad, Height = far ? pad : double.NaN,
                HorizontalAlignment = side switch { DockPanelGrip.Left => HorizontalAlignment.Left, DockPanelGrip.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch },
                VerticalAlignment = !far ? VerticalAlignment.Stretch : barOnTop ? VerticalAlignment.Bottom : VerticalAlignment.Top,
                Margin = side switch
                {
                    DockPanelGrip.Left => new Thickness(-pad, 0, 0, 0), DockPanelGrip.Right => new Thickness(0, 0, -pad, 0),
                    _ => barOnTop ? new Thickness(0, 0, 0, -pad) : new Thickness(0, -pad, 0, 0),
                },
            };
            void Mark() => mark.Opacity = grip.IsMouseCaptured ? .8 : grip.IsMouseOver ? .45 : 0;
            grip.MouseEnter += (_, _) => Mark(); grip.MouseLeave += (_, _) => Mark();
            grip.GotMouseCapture += (_, _) => Mark(); grip.LostMouseCapture += (_, _) => Mark();
            grip.MouseLeftButtonDown += (_, e) => press(side, e, grip);
            yield return grip;
        }
    }
}
