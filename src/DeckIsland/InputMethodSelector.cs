// Input methods: ported from BrimDeck (MoFeng2223/BrimDeck), adapted to DeckIsland.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeckIsland.Core;

namespace DeckIsland;

internal sealed class InputMethodSelector : Grid
{
    private const double RowHeight = 48, VerticalChrome = 82;
    private readonly TranslateTransform _highlightMove = new();
    private InputMethodCycle? _cycle;

    internal void Present(InputMethodCycle cycle, MainWindow deck, string hint)
    {
        if (ReferenceEquals(_cycle, cycle)) { MoveHighlight(cycle, instant: false); return; }
        _cycle = cycle;
        var work = deck.WorkDip;
        Width = Math.Min(320, Math.Max(1, (deck.Frame.Across ? work.Height : work.Width) / deck.Scale - 24));
        Height = Math.Min(VerticalChrome + cycle.Items.Count * RowHeight, Math.Max(1, (deck.Frame.Across ? work.Width : work.Height) / deck.Scale - 24));
        var root = new Grid { Margin = new Thickness(14, 8, 14, 10), Focusable = false };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
        var title = Text(Loc.T("输入法", "Input method"), 13, "PanelSecondary"); title.Margin = new Thickness(10, 0, 0, 0);
        root.Children.Add(title);
        // Every row has the same fixed columns. The whole list fits as one unit on a small display; selecting another item never
        // scrolls or changes any row's geometry.
        var list = new Grid { Width = Math.Max(1, Width - 30), Height = cycle.Items.Count * RowHeight };
        var mark = Text("›", 18, "PanelPrimary"); mark.HorizontalAlignment = HorizontalAlignment.Right; mark.Margin = new Thickness(0, 0, 8, 0);
        var highlight = new Border { Height = RowHeight, CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = _highlightMove, IsHitTestVisible = false, Child = mark };
        highlight.SetResourceReference(Border.BackgroundProperty, "PanelFillSelected");
        list.Children.Add(highlight);
        var rows = new StackPanel(); list.Children.Add(rows);
        foreach (var item in cycle.Items)
        {
            var row = new Grid { Height = RowHeight, Margin = new Thickness(10, 0, 10, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            var glyph = Text(item.Name.EnumerateRunes().FirstOrDefault().ToString(), 14, "PanelPrimary");
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            var icon = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Child = glyph, HorizontalAlignment = HorizontalAlignment.Left };
            icon.SetResourceReference(Border.BackgroundProperty, "PanelFill");
            row.Children.Add(icon);
            var name = Text(item.Name, 13, "PanelPrimary"); name.Margin = new Thickness(7, 0, 8, 0); name.ToolTip = item.Name;
            Grid.SetColumn(name, 1); row.Children.Add(name); AutomationProperties.SetName(row, item.Name);
            if (string.Equals(cycle.CurrentId, item.Id, StringComparison.OrdinalIgnoreCase))
            {
                var current = Text(Loc.T("已启用", "Active"), 10.5, "PanelTertiary"); current.Margin = new Thickness(0, 0, 20, 0);
                Grid.SetColumn(current, 2); row.Children.Add(current);
            }
            rows.Children.Add(row);
        }
        var view = new Viewbox { Child = list, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top };
        Grid.SetRow(view, 1); root.Children.Add(view);
        var help = Text(hint, 10.5, "PanelTertiary"); help.ToolTip = hint; help.Margin = new Thickness(10, 4, 0, 0);
        Grid.SetRow(help, 2); root.Children.Add(help);
        Children.Clear();
        Children.Add(root);
        AutomationProperties.SetName(this, Loc.T("输入法", "Input method"));
        MoveHighlight(cycle, instant: true);
    }

    private void MoveHighlight(InputMethodCycle cycle, bool instant)
    {
        double y = cycle.SelectedIndex * RowHeight;
        if (instant || !Soft.Enabled) { _highlightMove.BeginAnimation(TranslateTransform.YProperty, null); _highlightMove.Y = y; }
        else _highlightMove.BeginAnimation(TranslateTransform.YProperty, Soft.Fade(_highlightMove.Y, y, 160, Soft.Follow));
    }

    private static TextBlock Text(string text, double size, string resource)
    {
        var block = new TextBlock { Text = text, FontFamily = UI.PanelFont, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Focusable = false };
        block.SetResourceReference(TextBlock.ForegroundProperty, resource);
        return block;
    }
}
