namespace DeckIsland.Core;

/// <summary>A change to a note: Length characters at Start give way to Text, and the caret goes to Caret.</summary>
public readonly record struct NoteEdit(int Start, int Length, string Text, int Caret);

// Checklists in a note, which stays plain text: a line that starts with a box is an item. Pure, for every note editor.
public static class NoteChecklist
{
    public const string Open = "\u2610 ", Done = "\u2611 ";

    private static bool HasBox(string text, int start) => string.CompareOrdinal(text, start, Open, 0, 2) == 0 || string.CompareOrdinal(text, start, Done, 0, 2) == 0;
    private static int LineStart(string text, int at) => at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;
    private static int LineEnd(string text, int at) => text.IndexOfAny(['\r', '\n'], at) is var end && end < 0 ? text.Length : end;

    /// <summary>Gives the selected lines a box each, or takes the boxes away when all of them have one.</summary>
    public static NoteEdit Toggle(string text, int start, int length)
    {
        int from = LineStart(text, start), to = LineEnd(text, start + length);
        var lines = text[from..to].Split('\n');
        // A blank line between others gets none; a blank line alone starts a list.
        bool Counts(string line) => lines.Length == 1 || line.Trim().Length > 0;
        bool remove = lines.Where(Counts).All(line => HasBox(line, 0)) && lines.Any(Counts);
        string changed = string.Join('\n', lines.Select(line => !Counts(line) ? line : remove ? line[2..] : HasBox(line, 0) ? line : Open + line));
        int caret = length > 0 ? from + changed.Length : Math.Max(from, start + changed.Length - (to - from));
        return new(from, to - from, changed, caret);
    }

    /// <summary>Ticks or clears the box at a character; null where there is none.</summary>
    public static NoteEdit? Tick(string text, int at)
    {
        if (at < 0 || at >= text.Length || LineStart(text, at) != at || !HasBox(text, at)) return null;
        return new(at, 1, text[at] == Open[0] ? Done[..1] : Open[..1], at + 2);
    }

    /// <summary>Enter in an item starts the next one, and in an empty item ends the list; null elsewhere, where Enter is just Enter.</summary>
    public static NoteEdit? Enter(string text, int caret, string newLine)
    {
        int start = LineStart(text, caret), end = LineEnd(text, caret);
        if (!HasBox(text, start) || caret < start + 2) return null;
        return text[(start + 2)..end].Trim().Length == 0 ? new(start, end - start, "", start) : new(caret, 0, newLine + Open, caret + newLine.Length + 2);
    }
}
