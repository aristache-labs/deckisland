using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using G = DeckIsland.Core.DockReplacementWidgetGallery;

namespace DeckIsland;

// Settings → Dock → Widgets (Step 24), after Crest's WidgetsPage.tsx: a search over the widgets; the search box first, with its glow;
// every widget with Add (to a zone) or Remove and its versions as cards, the saved one ringed, the arrows moving between them; then
// Windows' own buttons. Picking saves at once and the bar redraws, as the other Dock pages. Each card shows the widget's icon on the
// bar's surface until its own face comes with its step (25-31).
public partial class SettingsWindow
{
    private string _widgetQuery = "";

    private void DockWidgetsPageRows(DockReplacementSettings d)
    {
        var search = new TextBox { Style = (Style)FindResource("SettingsField"), Text = _widgetQuery, Margin = new Thickness(0, 0, 0, 16), Height = 32 };
        AutomationProperties.SetName(search, Loc.T("搜索小组件", "Search widgets"));
        Outer.Children.Add(search);
        var list = new StackPanel();
        Outer.Children.Add(list);
        void Fill()
        {
            list.Children.Clear();
            var previous = _target;
            // The cards go into the list, not the page, so typing keeps the search box.
            _target = list;
            try { DockWidgetCards(_app.DockReplacement.Settings); }
            finally { _target = previous; }
        }
        search.TextChanged += (_, _) => { _widgetQuery = search.Text; Fill(); };
        Fill();
        if (_widgetQuery.Length > 0) Dispatcher.BeginInvoke(() => { search.Focus(); search.CaretIndex = search.Text.Length; });
    }

    private void DockWidgetCards(DockReplacementSettings d)
    {
        var rows = new List<FrameworkElement>();
        string box = DockReplacementItems.WindowsPrefix + "searchbox";
        if (G.Matches(box, DockItemInfo.Name(box), _widgetQuery, Loc.T))
        {
            rows.Add(DockWidgetRow(d, box, Loc.T("应用、文件、计算和设置", "Apps, files, sums and settings")));
            rows.Add(DockSwitch(Loc.T("搜索框彩色像素", "Coloured pixels in the search box"), d.SearchGlow, v => d.SearchGlow = v));
        }
        foreach (var id in DockReplacementItems.Widgets.Where(id => G.Matches(id, DockItemInfo.Name(id), _widgetQuery, Loc.T)))
        {
            var block = new StackPanel();
            block.Children.Add(DockWidgetRow(d, id, null));
            if (G.HasVersions(id)) block.Children.Add(DockVersions(d, id));
            if (id == "clock")
                block.Children.Add(DockSwitch(Loc.T("时钟显示秒数", "Show seconds"), d.ClockSeconds, v => d.ClockSeconds = v,
                    Loc.T("仅数字时钟。", "The digital clock only.")));
            rows.Add(block);
        }
        if (rows.Count > 0) DockCard(rows);

        var buttons = DockReplacementItems.WindowsButtons.Where(b => b != "searchbox").Select(b => DockReplacementItems.WindowsPrefix + b)
            .Where(id => G.Matches(id, DockItemInfo.Name(id), _widgetQuery, Loc.T)).Select(id => DockWidgetRow(d, id, null)).ToList();
        if (buttons.Count > 0)
        {
            SectionTitle(Loc.T("Windows 按钮", "Windows buttons"));
            DockCard(buttons);
        }
        if (rows.Count == 0 && buttons.Count == 0) DockCard([DockNote(Loc.T("没有结果", "No results"), Loc.T("换个词试试。", "Try another word."))]);
    }

    // A widget's icon and name, and Remove while it is on the bar or Add with the three zones while it is not.
    private FrameworkElement DockWidgetRow(DockReplacementSettings d, string id, string? hint)
    {
        Control action;
        if (DockReplacementItems.OnBar(d.Zones, id))
            action = DockGlyphButton("", Loc.T("移除", "Remove"), true, () => DockEdit(s => s.Zones = DockReplacementItems.Remove(s.Zones, id), rebuild: true));
        else
            action = DockMenuButton(Loc.T("添加", "Add"), Enum.GetValues<DockZone>().Select(z => (DockZoneName(z),
                (Action)(() => DockEdit(s => s.Zones = DockReplacementItems.Add(s.Zones, id, z), rebuild: true)))).ToList());
        var row = new Grid { MinHeight = 44 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glyph = new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 16, Foreground = UI.Brush(TextSecondary), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 12, 6) };
        labels.Children.Add(TextLine(DockItemInfo.Name(id), 13, TextPrimary));
        if (hint is not null) labels.Children.Add(DockCaption(hint));
        Grid.SetColumn(labels, 1);
        row.Children.Add(labels);
        action.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(action, 2);
        row.Children.Add(action);
        return row;
    }

    // A widget's versions as a radio group: a card each, the saved one ringed in the accent; a click or the arrows pick.
    private FrameworkElement DockVersions(DockReplacementSettings d, string id)
    {
        var choices = G.Choices(id, zones: _app.Settings.WorldClocks.Count > 0);
        int chosen = G.Chosen(id, d.WidgetVariants, d.ClockDate, zones: _app.Settings.WorldClocks.Count > 0);
        var group = new WrapPanel { Margin = new Thickness(28, 0, 0, 12) };
        AutomationProperties.SetName(group, Loc.T($"{DockItemInfo.Name(id)}版本", $"{DockItemInfo.Name(id)} version"));
        void Pick(int i) => DockEdit(s =>
        {
            if (G.Apply(s.WidgetVariants, s.ClockDate, id, choices[i]) is { } next) { s.WidgetVariants = next.Variants; s.ClockDate = next.Date; }
        }, rebuild: true);
        var accent = (Brush)FindResource("SettingsAccent");
        for (int i = 0; i < choices.Count; i++)
        {
            int at = i;
            string label = G.Label(choices[i], Loc.T);
            var surface = new Border
            {
                Height = 44, MinWidth = 72, CornerRadius = new CornerRadius(10), Background = UI.Brush("#1C1C1E"), Padding = new Thickness(14, 0, 14, 0),
                Child = new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            var caption = TextLine(label, 11.5, at == chosen ? TextPrimary : TextSecondary);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.Margin = new Thickness(6, 4, 6, 4);
            var card = new Border
            {
                CornerRadius = new CornerRadius(12), Padding = new Thickness(2), Margin = new Thickness(0, 0, 10, 10), Cursor = Cursors.Hand,
                BorderThickness = new Thickness(2), BorderBrush = at == chosen ? accent : Brushes.Transparent, Background = Brushes.Transparent,
                Focusable = true, FocusVisualStyle = null, Child = new StackPanel { Children = { surface, caption } },
            };
            AutomationProperties.SetName(card, label);
            AutomationProperties.SetItemStatus(card, at == chosen ? Loc.T("已选择", "Selected") : "");
            KeyboardNavigation.SetIsTabStop(card, at == chosen);
            card.MouseLeftButtonUp += (_, _) => Pick(at);
            card.KeyDown += (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Space) { Pick(at); e.Handled = true; return; }
                if (G.Step(e.Key.ToString(), at, choices.Count) is { } next) { Pick(next); e.Handled = true; }
            };
            card.GotKeyboardFocus += (_, _) => card.BorderBrush = accent;
            card.LostKeyboardFocus += (_, _) => card.BorderBrush = at == chosen ? accent : Brushes.Transparent;
            group.Children.Add(card);
        }
        return group;
    }
}
