using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;

namespace DeckIsland;

// A page's half-width sections in two columns with no hole between or under them: each column is packed, and the last section of
// the shorter one is stretched to the other's end. One column in a narrow window.
internal sealed class CardColumnsPanel : Panel
{
    private const double Gap = 20, TwoColumnsFrom = 1060;
    private int[] _columns = [];
    private double _sharedAt = -1;
    // One section, as wide as a column, in the middle of the page.
    public bool Centered { get; init; }
    // A centred section that needs more than a column's width.
    public double CenteredWidth { get; init; }

    private double Item(double width) => width < TwoColumnsFrom ? width
        : Math.Max((width - Gap) / 2, Centered ? Math.Min(CenteredWidth, width) : 0);

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? TwoColumnsFrom : available.Width;
        bool two = width >= TwoColumnsFrom;
        double item = Item(width);
        foreach (UIElement child in Children) child.Measure(new Size(item, double.PositiveInfinity));
        // Shared out again only when the width changes, so a section that grows while in use does not jump to the other column.
        if (_columns.Length != Children.Count || _sharedAt != width)
        {
            _sharedAt = width;
            _columns = two ? CardColumns.Balance([.. Children.Cast<UIElement>().Select(child => child.DesiredSize.Height)]) : new int[Children.Count];
        }
        return new Size(width, Math.Max(Height(0), Height(1)));
    }

    private new double Height(int column) => Children.Cast<UIElement>().Where((_, i) => _columns[i] == column).Sum(child => child.DesiredSize.Height);

    protected override Size ArrangeOverride(Size size)
    {
        bool two = size.Width >= TwoColumnsFrom;
        double item = Item(size.Width), end = Math.Max(Height(0), Height(1));
        double[] y = [0, 0];
        for (int i = 0; i < Children.Count; i++)
        {
            int column = _columns[i];
            bool last = Array.LastIndexOf(_columns, column) == i;
            double height = Children[i].DesiredSize.Height;
            // A lone section keeps its own height.
            if (last && two && Children.Count > 1) height = end - y[column];
            double x = Centered && two ? (size.Width - item) / 2 : column * (item + Gap);
            Children[i].Arrange(new Rect(x, y[column], item, height));
            y[column] += height;
        }
        return size;
    }
}
