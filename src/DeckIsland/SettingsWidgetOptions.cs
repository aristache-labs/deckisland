using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    // The cards a widget can open the page at (ShowPage).
    private readonly Dictionary<WidgetKind, FrameworkElement> _optionCards = [];

    // The clock's card: the time format, which reaches beyond the widget, and the cities under the user's own time.
    private void ClockOptions()
    {
        SectionTitle(WidgetLayout.Name(WidgetKind.Clock), description: Loc.T("你的时间，外加最多三个城市。城市按顺序列在你的时间下方；选“无”可跳过。",
            "Your time, plus up to three cities. Listed under your own time in this order; choose None to leave one out."));
        var formats = new UniformGrid { Columns = 3, Width = 234 };
        foreach (var (format, name) in new[]
        {
            (ClockTimeFormat.System, Loc.T("跟随系统", "System")),
            (ClockTimeFormat.Hour12, Loc.T("12 小时制", "12-hour")),
            (ClockTimeFormat.Hour24, Loc.T("24 小时制", "24-hour"))
        })
        {
            var choice = new RadioButton { Style = (Style)FindResource("SettingsSegment"), Content = name, IsChecked = S.TimeFormat == format, GroupName = "TimeFormat" };
            AutomationProperties.SetName(choice, Loc.T("时间格式 ", "Time format ") + name);
            choice.Checked += (_, _) => Change(s => s.TimeFormat = format);
            formats.Children.Add(choice);
        }
        Group(Describe(Row(Loc.T("时间格式 · 整个 DeckIsland", "Time format · All of DeckIsland"), SegmentBorder(formats)),
            Loc.T("收起时的时钟、提醒、活动时间和所有其他页面都会使用它。“跟随系统”沿用 Windows 的设置。", "The collapsed clock, reminders, event times and every other page use it. System follows Windows.")));

        string[] names = [Loc.T("无", "None"), .. WorldClocks.Cities.Select(item => item.City)];
        for (int i = 0; i < WorldClocks.Maximum; i++)
        {
            int index = i;
            string current = index < S.WorldClocks.Count ? S.WorldClocks[index] : "", title = Loc.T($"城市 {i + 1}", $"City {i + 1}");
            var city = WidgetChoice(title, names, Math.Max(0, Array.IndexOf(names, current)));
            city.Width = 210;
            city.SelectionChanged += (_, _) =>
            {
                if (city.SelectedIndex < 0) return;
                string picked = city.SelectedIndex == 0 ? "" : names[city.SelectedIndex];
                Change(s =>
                {
                    var list = new List<string>(s.WorldClocks);
                    while (list.Count < WorldClocks.Maximum) list.Add("");
                    list[index] = picked;
                    s.WorldClocks = list;
                });
            };
            Group(Row(title, city));
        }
        _optionCards[WidgetKind.Clock] = (FrameworkElement)Outer.Children[^1];
    }

    private Border OptionsCard(string title, string note, params FrameworkElement[] fields) =>
        OptionsCard(null, title, note, fields);

    private Border OptionsCard(FrameworkElement? titleIcon, string title, string note, params FrameworkElement[] fields)
    {
        titleIcon ??= _referenceLayout ? ReferenceSectionIcon(title) : null;
        var name = TextLine(title, _referenceLayout ? 18 : 15, TextPrimary, FontWeights.SemiBold);
        var about = TextLine(note, _referenceLayout ? 13 : 12.5, TextSecondary);
        about.TextWrapping = TextWrapping.Wrap;
        about.Margin = new Thickness(0, 3, 0, 0);
        FrameworkElement heading = name;
        if (titleIcon is not null)
        {
            titleIcon.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(titleIcon, Dock.Left);
            name.VerticalAlignment = VerticalAlignment.Center;
            heading = new DockPanel { Children = { titleIcon, name } };
        }
        var head = new StackPanel { Margin = new Thickness(20, 16, 20, 14), Children = { heading, about } };
        // The same frame as the page's other cards (Card): a header, a line across, then the form.
        var form = new StackPanel { Margin = new Thickness(20, 18, 20, 4) };
        foreach (var field in fields) form.Children.Add(field);
        return new Border
        {
            Tag = _referenceLayout && ReferenceCardCanShareRow(title) ? ReferenceCardTag : null,
            Background = UI.Brush(_palette.Card), CornerRadius = new CornerRadius(_referenceLayout ? 16 : 12), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 20), Child = new StackPanel { Children = { head, new Border { Height = 1, Background = UI.Brush(Divider) }, form } }
        };
    }

    // A label over its control, with a line of help under it.
    // A badge after the label marks a setting that reaches beyond this widget.
    private StackPanel Field(string label, FrameworkElement control, string help, string? badge = null)
    {
        var name = TextLine(label, 13, TextPrimary, FontWeights.SemiBold);
        name.VerticalAlignment = VerticalAlignment.Center;
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { name } };
        if (badge is not null)
            heading.Children.Add(new Border { Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 2, 8, 2), CornerRadius = new CornerRadius(10),
                VerticalAlignment = VerticalAlignment.Center, Background = (Brush)FindResource("SettingsAccentTint"),
                Child = TextLine(badge, 11, _palette.Accent, FontWeights.SemiBold) });
        var field = new StackPanel { Margin = new Thickness(0, 0, 0, 20), Children = { heading, control } };
        if (help.Length == 0) return field;
        var hint = TextLine(help, 12, TextTertiary);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 8, 0, 0);
        field.Children.Add(hint);
        return field;
    }

    // A thin line between rows that are not fields, such as a switch and a choice.
    private FrameworkElement Rule() => new Border { Height = 1, Background = UI.Brush(_palette.RowDivider), Margin = new Thickness(0, 0, 0, 16) };

    // A choice with its name and explanation at the left and its control at the right, like a switch row.
    private FrameworkElement ChoiceRow(string title, string help, FrameworkElement control)
    {
        control.VerticalAlignment = VerticalAlignment.Center;
        control.Margin = new Thickness(16, 0, 0, 0);
        var name = TextLine(title, 13, TextPrimary, FontWeights.SemiBold);
        var hint = TextLine(help, 12, TextTertiary);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 4, 0, 0);
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(control, Dock.Right);
        row.Children.Add(control);
        row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, hint } });
        return row;
    }

    // A yes-or-no option: its name and explanation at the left, the switch at the right.
    private FrameworkElement SwitchRow(string title, string help, bool value, Action<bool> changed)
    {
        var toggle = new CheckBox
        {
            Style = (Style)FindResource("SettingsToggle"), IsChecked = value, Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), ToolTip = title
        };
        AutomationProperties.SetName(toggle, title);
        toggle.Checked += (_, _) => changed(true);
        toggle.Unchecked += (_, _) => changed(false);
        var name = TextLine(title, 13, TextPrimary, FontWeights.SemiBold);
        var hint = TextLine(help, 12, TextTertiary);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 4, 0, 0);
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        row.Children.Add(new StackPanel { Children = { name, hint } });
        return row;
    }

    // Fields side by side in equal columns, 16 apart.
    private static Grid Columns(params FrameworkElement[] fields)
    {
        var grid = new Grid();
        for (int i = 0; i < fields.Length; i++)
        {
            if (i > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(fields[i], i * 2);
            grid.Children.Add(fields[i]);
        }
        return grid;
    }

}
