using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DeckIsland.Core;

namespace DeckIsland;

// What the three note editors share: the checklist (NoteChecklist) and the length a note can grow to.
internal static class NoteEditor
{
    public const string Icon = "M4 5.5h4v4H4zM4 14.5h4v4H4zM11.5 7.5H20M11.5 16.5H20";
    public static string ChecklistName => Loc.T("清单（Ctrl+Shift+C）", "Checklist (Ctrl+Shift+C)");

    public static void Attach(TextBox box)
    {
        // A note already longer than the limit is kept whole: it can only not grow.
        void Limit() => box.MaxLength = Math.Max(DeckSettings.MaxNoteLength, box.Text.Length);
        Limit();
        box.TextChanged += (_, _) => Limit();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { Toggle(box); e.Handled = true; }
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && box.SelectionLength == 0
                && NoteChecklist.Enter(box.Text, box.CaretIndex, Environment.NewLine) is { } edit) { Apply(box, edit); e.Handled = true; }
        };
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (BoxAt(box, e.GetPosition(box)) is not { } at || NoteChecklist.Tick(box.Text, at) is not { } edit) return;
            int caret = box.CaretIndex;
            Apply(box, edit with { Caret = caret });
            e.Handled = true;
        };
    }

    public static void Toggle(TextBox box) => Apply(box, NoteChecklist.Toggle(box.Text, box.SelectionStart, box.SelectionLength));

    // Through the selection, so that Undo takes it back.
    private static void Apply(TextBox box, NoteEdit edit)
    {
        box.Select(edit.Start, edit.Length);
        box.SelectedText = edit.Text;
        box.Select(Math.Clamp(edit.Caret, 0, box.Text.Length), 0);
    }

    // The character drawn under a point: the nearest one, or the one before it when the point is in that one's right half.
    private static int? BoxAt(TextBox box, Point point)
    {
        int near = box.GetCharacterIndexFromPoint(point, snapToText: true);
        for (int at = near; at >= 0 && at >= near - 1; at--)
        {
            if (at >= box.Text.Length) continue;
            var left = box.GetRectFromCharacterIndex(at);
            var right = box.GetRectFromCharacterIndex(at, trailingEdge: true);
            if (!left.IsEmpty && !right.IsEmpty && point.X >= left.X && point.X <= right.X && point.Y >= left.Top && point.Y <= left.Bottom) return at;
        }
        return null;
    }
}
