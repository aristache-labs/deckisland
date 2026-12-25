using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// The search above the page list: the list keeps the pages whose title or setting names have every word typed; opening one
// scrolls to the first setting that matches.
public sealed partial class SettingsWindow
{
    private TextBox? _navSearch;
    private string _navQuery = "";

    internal static bool SettingsMatch(string query, string text)
    {
        var folded = DockReplacementSearch.Fold(text);
        return DockReplacementSearch.Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => folded.Contains(word, StringComparison.Ordinal));
    }

    // Every word in the page's title, or in the title and one setting's name, so words from unrelated rows do not add up.
    private bool PageMatches(int page)
    {
        var title = SettingsPageTitle(page);
        return SettingsMatch(_navQuery, title)
            || SettingNames.TryGetValue(page, out var names) && names.Any(name => SettingsMatch(_navQuery, title + " " + Loc.T(name.Zh, name.En)));
    }

    private FrameworkElement NavigationSearch()
    {
        string name = Loc.T("搜索设置", "Search settings");
        var search = new TextBox
        {
            Style = (Style)FindResource("SettingsField"), Text = _navQuery, Height = 36, FontSize = 12.5,
            Padding = new Thickness(30, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center,
        };
        search.Loaded += (_, _) => { if (search.Template?.FindName("Chrome", search) is Border chrome) chrome.CornerRadius = new CornerRadius(10); };
        AutomationProperties.SetName(search, name); AutomationProperties.SetAcceleratorKey(search, "Ctrl+F");
        var icon = Stroke("M 7,2 A 5,5 0 1 0 7,12 A 5,5 0 1 0 7,2 M 10.6,10.6 L 14.5,14.5", 13, 13, TextSecondary);
        icon.HorizontalAlignment = HorizontalAlignment.Left; icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(11, 0, 0, 0); icon.IsHitTestVisible = false;
        var placeholder = TextLine(name, 12.5, TextSecondary);
        placeholder.VerticalAlignment = VerticalAlignment.Center; placeholder.Margin = new Thickness(32, 0, 8, 0); placeholder.IsHitTestVisible = false;
        placeholder.Visibility = _navQuery.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        search.TextChanged += (_, _) =>
        {
            _navQuery = search.Text.Trim();
            placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            BuildSettingsNavigation(_page);
        };
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && search.Text.Length > 0) { search.Clear(); e.Handled = true; }
            else if (e.Key == Key.Enter && _navigation.Children.OfType<Button>().FirstOrDefault() is { Tag: var _ } first)
            {
                first.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                e.Handled = true;
            }
        };
        _navSearch = search;
        return new Grid { Margin = new Thickness(12, 0, 12, 12), Children = { search, icon, placeholder } };
    }

    // After a page opens from a search, its first matching setting comes into view.
    private void ShowSearchedSetting()
    {
        if (_navQuery.Length == 0) return;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            var match = Descendants(_content).OfType<FrameworkElement>().FirstOrDefault(element =>
                element is TextBlock { Text.Length: > 0 } text && SettingsMatch(_navQuery, text.Text));
            match?.BringIntoView(new Rect(0, -80, 10, match.ActualHeight + 160));
        });
    }
}
