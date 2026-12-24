using DeckIsland.Core.Agents;
using DeckIsland.Protocol;

namespace DeckIsland.Core.Notices;

// Which of a notice's buttons show on the collapsed island. DeckIsland decides this by how the panel opens, not by the notice's
// level (dev-docs/brim-cli.md): where the pointer resting on the island opens the panel at once, a button there could not be
// reached before the panel covers it, and the notices page has the buttons anyway. DeckSettings.NoticeHoverStays keeps the
// panel closed while a notice shows, so that its buttons can be reached however short the delay.
public static class NoticeActions
{
    // With the panel opening on hover, the delay from which the island shows buttons, in milliseconds: time enough to reach one.
    public const int HoverDelayForButtons = 500;
    // Buttons the island shows at most; the notices page shows them all.
    public const int IslandLimit = 2;
    // The room the words keep beside the buttons, in DIPs before the island's scale: with less, a button goes. Enough for a few
    // characters, which scroll: the island keeps its size, and on a narrow one the button is what must stay in reach.
    public const double WordsRoom = 48;
    // A button's label at most, in DIPs before the island's scale; a longer one ends in an ellipsis.
    public const double LabelRoom = 96;

    // Whether the island shows buttons at all: the panel opens on a click, or on hover after a delay long enough, or hovering a
    // notice does not open it (DeckSettings.NoticeHoverStays); never on the indicator, which has no room, nor for a notice that
    // only takes a part's place.
    public static bool OnIsland(bool clickToExpand, int openDelayMs, IslandForm form, bool inPart, bool hoverStays = false)
        => form != IslandForm.Line && !inPart && (clickToExpand || hoverStays || openDelayMs >= HoverDelayForButtons);

    // Whether resting on a notice leaves the panel closed: the switch is on and the notice can show its buttons there.
    public static bool HoverStays(bool hoverStays, IslandForm form, bool inPart) => hoverStays && form != IslandForm.Line && !inPart;

    // Sender: one of the notice's own (Action). CopyCode: DeckIsland's own action for a recognized verification code.
    public enum ButtonKind { Sender, CopyCode }

    // Short: a shorter label for where the whole one does not fit (a narrow island); null when there is none.
    public sealed record Button(ButtonKind Kind, string Label, NoticeAction? Action = null, bool Primary = false, string? Short = null);

    // A command the island can show in place of its words: one line, short enough to be read as it scrolls.
    public const int CommandRoom = 80;
    public static bool ShowsCommand(Notice notice) => IsApproval(notice) && notice.Code.Length is > 0 and <= CommandRoom && !notice.Code.Contains('\n');
    private static bool IsApproval(Notice notice) => notice.Questions.Count == 0 && AgentKeys.Ask(notice.ReplaceKey) is not null;

    // What waits for "allow" and is not whole on the island is allowed on the notices page only, where it is. scrolls: whether words
    // too long for the island scroll; where they are cut instead, no command counts as shown. An agent that only follows
    // instructions (AgentConnect.AskCommand) writes its command in the body, of which the island shows the first line.
    public static IReadOnlyList<NoticeAction> OnIsland(Notice notice, IReadOnlyList<NoticeAction> actions, bool scrolls)
        => (notice.Code.Length > 0 ? scrolls && ShowsCommand(notice)
            : notice.Body.Length == 0 || scrolls && notice.Body.Length <= CommandRoom && !notice.Body.Trim().Contains('\n')) ? actions
            : [.. actions.Where(action => action.Key != AgentHook.Allow && !action.Key.StartsWith(AgentHook.AlwaysAllow, StringComparison.Ordinal))];

    // Opening links or apps belongs on the Notices page. The island keeps answers and copy actions.
    public static IReadOnlyList<Button> Pick(IReadOnlyList<NoticeAction> sender, bool hasCode, int limit = IslandLimit)
    {
        var buttons = new List<Button>();
        foreach (var action in sender.Where(action => action.Kind != NoticeActionKind.Open).OrderByDescending(action => action.Primary)) buttons.Add(new(ButtonKind.Sender, action.Label, action, action.Primary));
        if (hasCode) buttons.Add(new(ButtonKind.CopyCode, Loc.T("复制验证码", "Copy code"), Short: Loc.T("复制", "Copy")));
        // Without a main button of the sender's, the first one is drawn as the main one.
        if (buttons.Count > 0 && !buttons[0].Primary) buttons[0] = buttons[0] with { Primary = true };
        return buttons.Count > limit ? buttons.GetRange(0, Math.Max(0, limit)) : buttons;
    }

    // How many of the buttons show, by their widths: all while the words keep their room, else the first alone, else none.
    public static int Fit(IReadOnlyList<double> widths, double gap, double available, double wordsRoom)
    {
        if (widths.Count == 0) return 0;
        double all = widths.Sum() + gap * widths.Count;
        if (available - all >= wordsRoom) return widths.Count;
        return available - widths[0] - gap >= wordsRoom ? 1 : 0;
    }
}

// The backlight of a notice that stays until handled, when the notice itself says or implies one: the sender's own color, else
// one for a warning, an error or a success. Null leaves it to the level's style (NoticeStyle.Color).
public static class NoticeTones
{
    // The swatches of the settings (NoticeStyle.Swatches) that read as a warning, an error and a success.
    public const string Warning = "#EDA067", Error = "#EC7B7B", Success = "#6CC892";

    public static string? Glow(Notice notice) => notice.Glow ?? notice.Category switch
    {
        NoticeCategory.Warning => Warning, NoticeCategory.Error => Error, NoticeCategory.Success => Success, _ => null
    };
}
