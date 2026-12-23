namespace DeckIsland.Core;

// Shares a page's half-width sections between two columns so both end as level as they can.
public static class CardColumns
{
    // The column (0 or 1) of each section: the tallest are placed first, each in the shorter column.
    public static int[] Balance(IReadOnlyList<double> heights)
    {
        var columns = new int[heights.Count];
        double left = 0, right = 0;
        foreach (int i in Enumerable.Range(0, heights.Count).OrderByDescending(i => heights[i]))
        {
            columns[i] = left <= right ? 0 : 1;
            if (columns[i] == 0) left += heights[i]; else right += heights[i];
        }
        // The page's first section stays at the left.
        if (columns.Length > 0 && columns[0] == 1)
            for (int i = 0; i < columns.Length; i++) columns[i] = 1 - columns[i];
        return columns;
    }
}
