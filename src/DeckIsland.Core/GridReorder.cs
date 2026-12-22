namespace DeckIsland.Core;

// Drag reordering in a grid of equal cells, filled left to right, then down.
public static class GridReorder
{
    // The slot whose corner is nearest the dragged cell's.
    public static int NearestSlot(IReadOnlyList<(double X, double Y)> slots, double x, double y)
    {
        int nearest = 0;
        double best = double.MaxValue;
        for (int i = 0; i < slots.Count; i++)
        {
            double dx = slots[i].X - x, dy = slots[i].Y - y, distance = dx * dx + dy * dy;
            if (distance < best) (nearest, best) = (i, distance);
        }
        return nearest;
    }

    // Where the item at index sits once the item at from has moved to target.
    public static int SlotAfterMove(int index, int from, int target) =>
        index == from ? target : index > from && index <= target ? index - 1 : index < from && index >= target ? index + 1 : index;
}
