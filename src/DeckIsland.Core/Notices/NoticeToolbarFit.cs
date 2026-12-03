namespace DeckIsland.Core.Notices;

// How the notices page's source filter shows in its tool row: as words, as icons (only "全部" stays a word), or not at all.
public enum NoticeFilterForm { None, Text, Icons }

// The notices page's tool row, at the top of its right pane under the title: [sync] [pause] [filter] ... [magnifier]. The filter
// takes the room between the buttons and the magnifier: as words while they fit, as icons otherwise, then not at all (the magnifier
// stays, so that the search is reachable at any width). The open search box grows leftward from the magnifier over the filter, as
// wide as the room beside the buttons allows, up to BoxMost. All in DIPs.
public static class NoticeToolbarFit
{
    // The track's padding (both sides), a word's padding (both sides), "全部"'s padding in the icon form, an icon button, the gap
    // between icon buttons; the gap between the filter and the magnifier, between the buttons and the filter, and a button's width.
    public const double TrackPadding = 4, WordPadding = 16, AllPadding = 12, IconWidth = 26, IconGap = 1, FilterGap = 2, LeadGap = 6, ToolWidth = 24;
    public const double SearchButton = 28, BoxMost = 240;

    public readonly record struct Plan(NoticeFilterForm Form, double FilterWidth, double BoxWidth);

    // The filter's width as words, each word as wide as it is: words holds the width of each label, "全部" first.
    public static double TextWidth(IReadOnlyList<double> words) => TrackPadding + words.Sum(width => width + WordPadding);

    // The filter's width as icons: "全部" as a word, then one icon button for each other choice.
    public static double IconsWidth(double all, int icons) => TrackPadding + all + AllPadding + icons * (IconWidth + IconGap);

    // row: the pane's inner width; leading: the width of the buttons at its left; words: the width of each label of the filter
    // ("全部" first), empty when the filter is not shown.
    public static Plan Fit(double row, double leading, IReadOnlyList<double> words)
    {
        double box = Math.Max(SearchButton, Math.Min(BoxMost, row - leading - LeadGap));
        if (words.Count == 0) return new(NoticeFilterForm.None, 0, box);
        double room = row - leading - LeadGap - SearchButton - FilterGap;
        double text = TextWidth(words);
        if (text <= room) return new(NoticeFilterForm.Text, text, box);
        double icons = IconsWidth(words[0], words.Count - 1);
        return icons <= room ? new(NoticeFilterForm.Icons, icons, box) : new(NoticeFilterForm.None, 0, box);
    }
}
