using DeckIsland.Core;

internal static class CardColumnsTests
{
    public static void Run(Action<string, bool> check)
    {
        check("Two sections stand side by side", CardColumns.Balance([200, 400]).SequenceEqual([0, 1]));
        check("Short sections stack beside a tall one", CardColumns.Balance([300, 330, 210, 440]).SequenceEqual([0, 1, 0, 1])
            || CardColumns.Balance([300, 330, 210, 440]).SequenceEqual([0, 0, 1, 1]));
        check("The first section stays at the left", CardColumns.Balance([100, 500])[0] == 0);
        check("No sections give no columns", CardColumns.Balance([]).Length == 0);
    }
}
