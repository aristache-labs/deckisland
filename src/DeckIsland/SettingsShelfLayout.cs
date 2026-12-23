using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using DeckIsland.Core;

namespace DeckIsland;

// "页面布局", first in the clipboard's group ("中转站"): which columns the clipboard and file transfer page shows, and, when it
// shows both, how it arranges them, chosen on cards with a diagram of each arrangement (ShelfArrangementPreview). With one column
// there is nothing to arrange, so the arrangement and its settings are hidden. Under the cards stand the settings of the arrangement
// chosen, and only those, as on the collapsed view's page: side by side, how the width is shared between the columns, which
// dragging the divider on the panel also sets; stacked, the further ways of bringing the other card forward
// (MainWindow.ShelfArrange.cs). Below them, for each column the page shows, the way that column shows its entries (ClipView,
// FileView), chosen on cards as well (ShelfViewPreview).
public partial class SettingsWindow
{
    internal const int ShelfLayoutSettingsPage = 17;

    private static string ArrangementName(ShelfArrangement arrangement) =>
        arrangement == ShelfArrangement.Split ? Loc.T("并排", "Side by side") : Loc.T("叠放", "Stacked");

    private void ShelfLayoutSettings()
    {
        FrameworkElement? arranging = null, clips = null, files = null, widths = null;
        // The arrangement shows with both columns; each column's own cards show while the page shows that column.
        void Show(ShelfShown shown)
        {
            if (arranging is null || clips is null || files is null || widths is null) return;
            widths.Visibility = shown == ShelfShown.Both && S.ShelfArrangement == ShelfArrangement.Split ? Visibility.Visible : Visibility.Collapsed;
            arranging.Visibility = shown == ShelfShown.Both ? Visibility.Visible : Visibility.Collapsed;
            clips.Visibility = shown != ShelfShown.Files ? Visibility.Visible : Visibility.Collapsed;
            files.Visibility = shown != ShelfShown.Clipboard ? Visibility.Visible : Visibility.Collapsed;
        }
        SectionTitle(Loc.T("显示内容", "Show"), description: Loc.T("中转站显示剪贴板、文件中转，或两者都显示。", "The clipboard, the file transfer, or both."));
        Group(MusicChoice(Loc.T("显示内容", "Show"), S.ShelfShown,
            [(ShelfShown.Clipboard, Loc.T("剪贴板", "Clipboard")), (ShelfShown.Files, Loc.T("文件中转", "File transfer")), (ShelfShown.Both, Loc.T("都显示", "Both"))],
            value => { Change(s => s.ShelfShown = value); Show(value); }));
        widths = ColumnWidths();
        arranging = Collect(() => Arrangement(() => Show(S.ShelfShown)));
        clips = Collect(() => ViewCards(Loc.T("剪贴板的显示方式", "How the clipboard shows entries"), Loc.T("每条剪贴板内容的样子。", "The look of each clipboard entry."), "ShelfClipView",
            [(ClipView.Single, Loc.T("单行", "One line")), (ClipView.Three, Loc.T("三行", "Three lines")), (ClipView.Blocks, Loc.T("方块", "Blocks"))],
            S.ShelfClipView, value => { if (S.ShelfClipView != value) Change(s => s.ShelfClipView = value); }, value => ShelfViewPreview.Create(value, _palette)));
        files = Collect(() => ViewCards(Loc.T("文件中转的显示方式", "How the file transfer shows files"), Loc.T("每个中转文件的样子。", "The look of each parked file."), "ShelfFileView",
            [(FileView.Single, Loc.T("单行", "One line")), (FileView.Two, Loc.T("双行", "Two lines")), (FileView.Grid, Loc.T("网格", "Grid")),
                (FileView.Row, Loc.T("横排", "Row")), (FileView.Column, Loc.T("竖排", "Column"))],
            S.ShelfFileView, value =>
            {
                if (S.ShelfFileView != value) Change(s => s.ShelfFileView = value);
                // The widths' slider reaches as far as the way chosen lets the file transfer narrow.
                if (_shareSlider is { } slider) slider.Maximum = 100 - ShelfLayout.LeastShare(value);
            }, value => ShelfViewPreview.Create(value, _palette)));
        // Each holds cards of its own, beside the one above (Outer).
        Outer.Children.Add(arranging); Outer.Children.Add(clips); Outer.Children.Add(files);
        Show(S.ShelfShown);
    }

    // A row of cards that choose one way of showing a column, each with its diagram and its name under it; the cards share the
    // row's width. Choosing does not open the panel.
    private void ViewCards<T>(string title, string description, string group, IReadOnlyList<(T Value, string Name)> choices, T current, Action<T> choose, Func<T, FrameworkElement> preview) where T : struct, Enum
    {
        SectionTitle(title, description: description);
        var cards = new UniformGrid { Columns = choices.Count, Margin = new Thickness(-6, -3, -6, 10) };
        foreach (var (value, name) in choices)
        {
            var card = new RadioButton
            {
                Style = (Style)FindResource("SettingsChoice"), Content = preview(value), Margin = new Thickness(6, 3, 6, 0), Tag = name, GroupName = group,
                IsChecked = EqualityComparer<T>.Default.Equals(current, value)
            };
            AutomationProperties.SetName(card, name);
            card.Checked += (_, _) => choose(value);
            cards.Children.Add(card);
        }
        Target.Children.Add(cards);
    }

    // changed: told after another arrangement is chosen.
    private void Arrangement(Action changed)
    {
        SectionTitle(Loc.T("排列方式", "Arrangement"), description: Loc.T("两栏并排，或叠在一起切换。", "The two columns side by side, or stacked to switch between."));
        // Two cards over the whole row, as the collapsed style's three are, with the same room for the focus ring. Their diagrams
        // are wider than those, so the cards are no taller (ShelfArrangementPreview).
        var cards = new UniformGrid { Columns = 2, Margin = new Thickness(-6, -3, -6, 10) };
        var options = new Grid();
        // The settings of an arrangement: stacked, the ways of switching.
        void Show(ShelfArrangement arrangement, ShelfArrangement? previous)
        {
            var incoming = Collect(() =>
            {
                // Side by side, the widths have a card of their own at the top (ColumnWidths).
                if (arrangement == ShelfArrangement.Stacked)
                {
                    Group(MusicChoice(Loc.T("堆叠位置", "Stack position"), S.ShelfSameSideStack,
                        [(false, Loc.T("异侧堆叠", "Opposite sides")), (true, Loc.T("同侧堆叠", "Same side"))],
                        value => Change(s => s.ShelfSameSideStack = value)));
                    SectionTitle(Loc.T("切换方式", "Switching"), help: () => Loc.T(
                        "单击侧条、卡片标题或当前页图标也能切换。",
                        "A click on the side strip, the card's title or the current page's icon switches as well."));
                    Group(Toggle(Loc.T("指针悬停在侧条时切换", "Switch when the pointer hovers over the side strip"), S.ShelfHoverSwitch, value => Change(s => s.ShelfHoverSwitch = value)),
                        Toggle(Loc.T("按下鼠标中键切换", "Switch with a middle click"), S.ShelfMiddleSwitch, value => Change(s => s.ShelfMiddleSwitch = value)),
                        Toggle(Loc.T("触控板双指横滑或 Shift + 滚轮切换", "Switch with a two-finger sideways swipe or Shift + wheel"), S.ShelfSwipeSwitch, value => Change(s => s.ShelfSwipeSwitch = value)));
                }
            });
            SwapOptions(options, incoming, previous is { } from && from != arrangement ? (arrangement > from ? 1 : -1) : 0);
        }
        foreach (var arrangement in Enum.GetValues<ShelfArrangement>())
        {
            // The diagrams stand still, whatever the pointer does and whatever the widths are set to: they only say what the
            // arrangement is.
            var card = new RadioButton
            {
                Style = (Style)FindResource("SettingsChoice"), Content = ShelfArrangementPreview.Create(arrangement, _palette),
                Margin = new Thickness(6, 3, 6, 0), Tag = ArrangementName(arrangement), GroupName = "ShelfArrangement", IsChecked = S.ShelfArrangement == arrangement
            };
            AutomationProperties.SetName(card, ArrangementName(arrangement));
            card.Checked += (_, _) =>
            {
                var previous = S.ShelfArrangement;
                if (previous != arrangement) Change(s => s.ShelfArrangement = arrangement);
                Show(arrangement, previous); changed();
            };
            cards.Children.Add(card);
        }
        // The cards in the arrangement's card; its options, cards of their own, after it.
        Target.Children.Add(cards); Outer.Children.Add(options);
        Show(S.ShelfArrangement, null);
    }

    // "两栏宽度": a slider that stands for the divider; moved to the right it widens the clipboard, as the divider does on the
    // panel. Both shares are written under the card's title. Returns the card.
    private Slider? _shareSlider;
    private bool _shareFollowing;
    // The divider was dragged on the panel: the slider follows it.
    internal void ShelfShareChanged()
    {
        if (!IsLoaded || _page != ShelfLayoutSettingsPage || _shareSlider is not { IsLoaded: true } slider) return;
        _shareFollowing = true;
        try { slider.Value = Math.Clamp(100 - ShelfLayout.ClampShare(S.ShelfFileShare, S.ShelfFileView), slider.Minimum, slider.Maximum); }
        finally { _shareFollowing = false; }
    }
    private FrameworkElement ColumnWidths()
    {
        // In one column the file transfer may be a narrow strip (ShelfLayout.LeastShare), so the clipboard may take more.
        double least = 100 - ShelfLayout.MaxShare, most = 100 - ShelfLayout.LeastShare(S.ShelfFileView);
        var slider = new Slider
        {
            Style = (Style)FindResource("SettingsSlider"), Minimum = least, Maximum = most, Value = Math.Clamp(100 - ShelfLayout.ClampShare(S.ShelfFileShare, S.ShelfFileView), least, most),
            SmallChange = 1, LargeChange = 5, IsMoveToPointEnabled = true, Width = 180,
            Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center
        };
        var number = TextLine("", 13, TextPrimary, FontWeights.SemiBold); number.HorizontalAlignment = HorizontalAlignment.Center;
        Typography.SetNumeralAlignment(number, FontNumeralAlignment.Tabular);
        var pill = new Border { Child = number, Width = 70, Padding = new Thickness(0, 4, 0, 5), CornerRadius = new CornerRadius(7), Background = UI.Brush(_palette.Dark ? "#26262D" : "#E8EAF1"), VerticalAlignment = VerticalAlignment.Center };
        var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, pill } };
        TextBlock? shares = null;
        string Shares() => Loc.T($"剪贴板 {slider.Value:0}% · 文件中转 {100 - slider.Value:0}%", $"Clipboard {slider.Value:0}% · File transfer {100 - slider.Value:0}%");
        void Show()
        {
            double clips = slider.Value;
            number.Text = clips.ToString("0", CultureInfo.InvariantCulture) + " %";
            if (shares is not null) shares.Text = Shares();
            AutomationProperties.SetName(slider, Loc.T($"两栏宽度：剪贴板 {clips:0}%，文件中转 {100 - clips:0}%", $"Column widths: clipboard {clips:0}%, file transfer {100 - clips:0}%"));
        }
        Show();
        _shareSlider = slider;
        KeepPreview(slider);
        // The panel opens on the page while the widths are set here, as it does for a page's size, so the change is seen. While the
        // thumb is dragged the panel's columns follow it directly, as they follow the divider, and nothing is saved until it is
        // let go: saving applies all the settings again, which is too slow to do for every step of a drag.
        bool dragging = false;
        double Share() => Math.Round(100 - slider.Value, 1);
        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
        {
            dragging = true;
            if (!DeckPages.Shown(S, DeckPage.Clipboard)) return;
            _preview = true; _app.PreviewDeck.Preview(true); _app.PreviewDeck.SelectPage(DeckPage.Clipboard, remember: false);
        }));
        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            dragging = false;
            double share = Share();
            if (Math.Abs(share - S.ShelfFileShare) >= .05) Change(s => s.ShelfFileShare = share);
            _app.PreviewDeck.PreviewShelfShare(null);
        }));
        slider.ValueChanged += (_, _) =>
        {
            Show();
            // Following the panel's divider, the share is already saved: it is not written back.
            if (_shareFollowing) return;
            double share = Share();
            if (dragging) _app.PreviewDeck.PreviewShelfShare(share);
            else if (Math.Abs(share - S.ShelfFileShare) >= .05) Resize(s => s.ShelfFileShare = share, DeckPage.Clipboard);
        };
        _cardBody = null;
        Card(Loc.T("两栏宽度", "Column widths"), Shares(), null, () => Loc.T(
            "在面板上拖动分隔线也能调整。双击分隔线，恢复为剪贴板 60%、文件中转 40%。",
            "Dragging the divider on the panel works as well. A double-click on it gives back 60% for the clipboard and 40% for the file transfer."),
            Row(Loc.T("剪贴板占比", "Clipboard share"), line));
        shares = _cardAbout;
        return (FrameworkElement)Outer.Children[^1];
    }
}
