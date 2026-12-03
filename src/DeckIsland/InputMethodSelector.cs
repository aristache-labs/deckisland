// Input methods: ported from BrimDeck (MoFeng2223/BrimDeck), adapted to DeckIsland.
// BrimDeck opens the island into this list; DeckIsland has no such transient page, so the same vertical list floats in the
// middle of the island's display while the shortcut is held, in the panel theme's colors, never taking focus.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeckIsland.Core;

namespace DeckIsland;

internal sealed class InputMethodSelector : Window
{
    private const int GwlExStyle = -20, NoActivate = 0x08000000, ToolWindow = 0x80, Transparent = 0x20;
    private const double RowHeight = 48, VerticalChrome = 82;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);

    private readonly Border _card = new() { CornerRadius = new CornerRadius(18) };
    private readonly TranslateTransform _highlightMove = new();
    private InputMethodCycle? _cycle;

    internal InputMethodSelector()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false;
        Topmost = true; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Focusable = false; Opacity = 0;
        Content = _card;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, GwlExStyle, GetWindowLong(handle, GwlExStyle) | NoActivate | ToolWindow | Transparent);
        };
    }

    internal void Present(InputMethodCycle cycle, MainWindow deck, string hint)
    {
        if (ReferenceEquals(_cycle, cycle)) { MoveHighlight(cycle, instant: false); return; }
        _cycle = cycle;
        var look = deck.Look;
        var work = deck.WorkDip;
        Width = Math.Min(320, Math.Max(1, work.Width - 24));
        Height = Math.Min(VerticalChrome + cycle.Items.Count * RowHeight, Math.Max(130, work.Height - 80));
        _card.Background = UI.Brush(look.Hex("surface"));
        var root = new Grid { Margin = new Thickness(14, 8, 14, 10), Focusable = false };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
        var title = Text(Loc.T("输入法", "Input method"), 13, look.Secondary); title.Margin = new Thickness(10, 0, 0, 0);
        root.Children.Add(title);
        // Every row has the same fixed columns. The whole list fits as one unit on a small display; selecting another item never
        // scrolls or changes any row's geometry.
        var list = new Grid { Width = Math.Max(1, Width - 28), Height = cycle.Items.Count * RowHeight };
        var mark = Text("›", 18, look.Primary); mark.HorizontalAlignment = HorizontalAlignment.Right; mark.Margin = new Thickness(0, 0, 8, 0);
        list.Children.Add(new Border { Height = RowHeight, CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = _highlightMove, IsHitTestVisible = false, Background = UI.Brush(look.Hex("track")), Child = mark });
        var rows = new StackPanel(); list.Children.Add(rows);
        foreach (var item in cycle.Items)
        {
            var row = new Grid { Height = RowHeight, Margin = new Thickness(10, 0, 10, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            var glyph = Text(item.Name.EnumerateRunes().FirstOrDefault().ToString(), 14, look.Primary);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Child = glyph, HorizontalAlignment = HorizontalAlignment.Left,
                Background = UI.Brush(look.Hex("track")) });
            var name = Text(item.Name, 13, look.Primary); name.Margin = new Thickness(7, 0, 8, 0); name.ToolTip = item.Name;
            Grid.SetColumn(name, 1); row.Children.Add(name); AutomationProperties.SetName(row, item.Name);
            if (string.Equals(cycle.CurrentId, item.Id, StringComparison.OrdinalIgnoreCase))
            {
                var current = Text(Loc.T("已启用", "Active"), 10.5, look.Secondary); current.Margin = new Thickness(0, 0, 20, 0);
                Grid.SetColumn(current, 2); row.Children.Add(current);
            }
            rows.Children.Add(row);
        }
        var view = new Viewbox { Child = list, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top };
        Grid.SetRow(view, 1); root.Children.Add(view);
        var help = Text(hint, 10.5, look.Secondary); help.ToolTip = hint; help.Margin = new Thickness(10, 4, 0, 0);
        Grid.SetRow(help, 2); root.Children.Add(help);
        _card.Child = root;
        AutomationProperties.SetName(this, Loc.T("输入法", "Input method"));
        Left = work.X + (work.Width - Width) / 2; Top = work.Y + (work.Height - Height) / 2;
        MoveHighlight(cycle, instant: true);
        if (!IsVisible) Show();
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Soft.Enabled ? 120 : 0)));
    }

    private void MoveHighlight(InputMethodCycle cycle, bool instant)
    {
        double y = cycle.SelectedIndex * RowHeight;
        if (instant || !Soft.Enabled) { _highlightMove.BeginAnimation(TranslateTransform.YProperty, null); _highlightMove.Y = y; }
        else _highlightMove.BeginAnimation(TranslateTransform.YProperty, Soft.Fade(_highlightMove.Y, y, 160, Soft.Follow));
    }

    private static TextBlock Text(string text, double size, string color) => new()
    {
        Text = text, FontFamily = UI.PanelFont, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis, Focusable = false, Foreground = UI.Brush(color)
    };

    internal void Dismiss()
    {
        _cycle = null;
        if (!IsVisible) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(Soft.Enabled ? 140 : 0));
        fade.Completed += (_, _) => { if (_cycle is null) Hide(); };
        BeginAnimation(OpacityProperty, fade);
    }
}
