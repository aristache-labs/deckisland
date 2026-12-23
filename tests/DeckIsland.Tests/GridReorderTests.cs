using DeckIsland.Core;

internal static class GridReorderTests
{
    public static void Run(Action<string, bool> check)
    {
        // Two columns, three cards: 0 1 / 2.
        (double, double)[] slots = [(0, 0), (100, 0), (0, 50)];
        check("A card dragged right takes the right slot", GridReorder.NearestSlot(slots, 90, 10) == 1);
        check("A card dragged down takes the lower slot", GridReorder.NearestSlot(slots, 10, 40) == 2);
        check("A card over the empty cell takes a neighbouring slot", GridReorder.NearestSlot(slots, 100, 50) is 1 or 2);
        int[] Order(int from, int target) => [.. Enumerable.Range(0, 4).OrderBy(i => GridReorder.SlotAfterMove(i, from, target))];
        check("Moving a card later shifts the ones between it back", Order(0, 2).SequenceEqual([1, 2, 0, 3]));
        check("Moving a card earlier shifts the ones between it on", Order(3, 1).SequenceEqual([0, 3, 1, 2]));
        check("A card dropped where it was changes nothing", Order(1, 1).SequenceEqual([0, 1, 2, 3]));
    }
}
