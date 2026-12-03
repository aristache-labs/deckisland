namespace DeckIsland.Core.Notices;

// How the notices page's source filter shows in its tool row: as words, as icons (only "全部" stays a word), or not at all.
public enum NoticeFilterForm { None, Text, Icons }

// The notices page's two rows in its right pane: [filter] ... [read all] [unread], then [title count] ... [sync] [pause] [magnifier].
// The filter takes the room the buttons leave: as words while they fit, as icons otherwise, then not at all. The magnifier is in
// the second row, so that the search is reachable at any width; its box grows leftward over the sync and pause buttons. In DIPs.
public static class NoticeToolbarFit
{
    // The track's padding (both sides), a word's padding (both sides), "全部"'s padding in the icon form, an icon button, the gap
    // between icon buttons; the gap between the filter and the buttons at its right, and the gap kept between the search box and the title.
    public const double TrackPadding = 4, WordPadding = 16, AllPadding = 12, IconWidth = 26, IconGap = 1, LeadGap = 8, TitleGap = 20;
    public const double SearchButton = 28, BoxMost = 240;

    public readonly record struct Plan(NoticeFilterForm Form, double FilterWidth);

    // The filter's width as words, each word as wide as it is: words holds the width of each label, "全部" first.
    public static double TextWidth(IReadOnlyList<double> words) => TrackPadding + words.Sum(width => width + WordPadding);

    // The filter's width as icons: "全部" as a word, then one icon button for each other choice.
    public static double IconsWidth(double all, int icons) => TrackPadding + all + AllPadding + icons * (IconWidth + IconGap);

    // The first row: the filter at the left, "全部已读" and "未读" at the right. row: its width; trailing: the width of those two
    // buttons (0 when they are not shown); words: the width of each label of the filter ("全部" first), empty when it is not shown.
    public static Plan Fit(double row, double trailing, IReadOnlyList<double> words)
    {
        if (words.Count == 0) return new(NoticeFilterForm.None, 0);
        double room = row - trailing - LeadGap;
        double text = TextWidth(words);
        if (text <= room) return new(NoticeFilterForm.Text, text);
        double icons = IconsWidth(words[0], words.Count - 1);
        return icons <= room ? new(NoticeFilterForm.Icons, icons) : new(NoticeFilterForm.None, 0);
    }

    // The search box in the title row: from the magnifier leftward over the buttons, up to BoxMost, stopping TitleGap short of
    // the title and its count (headWidth: their width, with the gap between them); never narrower than the magnifier.
    public static double Box(double row, double headWidth) => Math.Max(SearchButton, Math.Min(BoxMost, row - headWidth - TitleGap));
}
