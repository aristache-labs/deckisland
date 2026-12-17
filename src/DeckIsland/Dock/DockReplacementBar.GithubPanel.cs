using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using G = DeckIsland.Core.DockReplacementGithub;

namespace DeckIsland;

// The panel the GitHub widget opens over the bar, after Crest's: the login with its avatar and the year's figures (last year, today,
// streak, longest), the contribution squares of the last half year, and how long ago they were read. Refresh reads them again; the
// sliders open the widgets' settings. The data is the widget's own (DockGithub).
internal sealed partial class DockReplacementBar
{
    private const int GithubWeeks = 27;
    private const double GithubCell = 12, GithubGap = 3, GithubWidth = GithubWeeks * (GithubCell + GithubGap) - GithubGap + 24, GithubHeight = 236;
    private static readonly Brush[] GithubShades = [.. new[] { 0x0E4429, 0x006D32, 0x26A641, 0x39D353 }.Select(c =>
    {
        var b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return (Brush)b;
    })];

    private void ToggleGithub(FrameworkElement from)
    {
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("github", from, (GithubWidth + chrome, GithubHeight + chrome), GithubView, focus: from.IsKeyboardFocused);
    }

    private FrameworkElement GithubView()
    {
        var host = new ContentControl { Width = GithubWidth, Height = GithubHeight, IsTabStop = false };
        void Build() => host.Content = GithubBody(PanelTheme.Main);
        void Changed() => host.Dispatcher.BeginInvoke(Build, DispatcherPriority.Background);
        var again = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        again.Tick += (_, _) => Build();
        host.Loaded += (_, _) => { DockGithub.Changed += Changed; again.Start(); };
        host.Unloaded += (_, _) => { DockGithub.Changed -= Changed; again.Stop(); };
        DockGithub.Ensure(_settings.GithubUser, _settings.GithubRepo, false);
        Build();
        return host;
    }

    private FrameworkElement GithubBody(PanelLook look)
    {
        string user = _settings.GithubUser;
        var root = new Grid();
        for (int i = 0; i < 4; i++) root.RowDefinitions.Add(new RowDefinition { Height = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        void Place(FrameworkElement element, int row) { Grid.SetRow(element, row); root.Children.Add(element); }

        // The title with refresh and settings.
        var head = new Grid { Height = 26 };
        var title = UI.Centered("GitHub", 15, look.Primary, FontWeights.SemiBold); title.HorizontalAlignment = HorizontalAlignment.Left;
        head.Children.Add(title);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        tools.Children.Add(GithubKey("\uE72C", Loc.T("刷新", "Refresh"), look, () => { DockGithub.Invalidate(); DockGithub.Ensure(user, _settings.GithubRepo, false); }));
        tools.Children.Add(GithubKey("\uE713", Loc.T("设置", "Settings"), look, () => { Panel.Close(); Host.OpenSettingsPage(SettingsWindow.DockWidgetsPage); }));
        head.Children.Add(tools);
        Place(head, 0);

        if (DockGithub.Calendar is not { } c || c.User != user || c.Days.Count == 0)
        {
            var note = UI.Centered(DockGithub.Error ?? Loc.T("正在读取…", "Reading…"), 13, look.Secondary);
            Place(note, 2);
            return root;
        }
        var today = DateOnly.FromDateTime(DateTime.Now);
        var (todayCount, _) = G.Today(c.Days, today);
        var (streak, longest) = GithubStreaks(c.Days, today);

        // The login and the figures.
        var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 12) };
        who.Children.Add(GithubAvatar(user, look));
        var name = UI.Centered(user, 13, look.Primary, FontWeights.SemiBold);
        name.Margin = new Thickness(8, 0, 14, 0); name.Cursor = System.Windows.Input.Cursors.Hand;
        name.MouseLeftButtonUp += (_, _) => WindowsButtons.Open($"https://github.com/{user}");
        who.Children.Add(name);
        (string Label, string Value)[] figures =
        [
            (Loc.T("过去一年", "Last year"), c.Days.Sum(d => d.Count).ToString(CultureInfo.CurrentCulture)),
            (Loc.T("今天", "Today"), todayCount.ToString(CultureInfo.CurrentCulture)),
            (Loc.T("连续", "Streak"), Days(streak)),
            (Loc.T("最长", "Longest"), Days(longest)),
        ];
        foreach (var (label, value) in figures)
        {
            var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            pair.Children.Add(UI.Centered(label, 11.5, look.Tertiary));
            var figure = UI.Centered(value, 12, look.Primary, FontWeights.SemiBold); figure.Margin = new Thickness(6, 0, 0, 0);
            pair.Children.Add(figure);
            who.Children.Add(pair);
        }
        Place(who, 1);

        Place(GithubSquares(c.Days, look), 2);
        var ago = UI.Centered(Ago(c.At), 11.5, look.Tertiary); ago.HorizontalAlignment = HorizontalAlignment.Left; ago.Margin = new Thickness(0, 10, 0, 0);
        Place(ago, 3);
        return root;
    }

    private static string Days(int n) => n == 1 ? Loc.T("1 天", "1 day") : Loc.T($"{n} 天", $"{n} days");

    private static string Ago(DateTime readUtc)
    {
        var span = DateTime.UtcNow - readUtc;
        if (span < TimeSpan.FromMinutes(1)) return Loc.T("刚刚", "just now");
        return span < TimeSpan.FromHours(1) ? Loc.T($"{(int)span.TotalMinutes} 分钟前", $"{(int)span.TotalMinutes} min ago") : Loc.T($"{(int)span.TotalHours} 小时前", $"{(int)span.TotalHours} h ago");
    }

    // The days in a row up to today (or to yesterday while today has none yet), and the longest run in the year.
    private static (int Streak, int Longest) GithubStreaks(IReadOnlyList<GithubDay> days, DateOnly today)
    {
        int longest = 0, run = 0;
        foreach (var d in days) { run = d.Count > 0 ? run + 1 : 0; longest = Math.Max(longest, run); }
        int streak = 0;
        var at = days.Any(d => d.Date == today && d.Count > 0) ? today : today.AddDays(-1);
        var counts = days.ToDictionary(d => d.Date, d => d.Count);
        while (counts.TryGetValue(at, out int n) && n > 0) { streak++; at = at.AddDays(-1); }
        return (streak, longest);
    }

    // Weeks as columns, Sunday on top as GitHub draws them; the empty shade is the ink, dimmed.
    private FrameworkElement GithubSquares(IReadOnlyList<GithubDay> days, PanelLook look)
    {
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        for (int i = 0; i < GithubWeeks; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(GithubCell + (i < GithubWeeks - 1 ? GithubGap : 0)) });
        for (int i = 0; i < 7; i++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(GithubCell + (i < 6 ? GithubGap : 0)) });
        var last = days[^1].Date;
        var lastSunday = last.AddDays(-(int)last.DayOfWeek);
        var empty = UI.Brush(look.Primary); 
        foreach (var d in days)
        {
            int week = GithubWeeks - 1 - (lastSunday.DayNumber - d.Date.AddDays(-(int)d.Date.DayOfWeek).DayNumber) / 7;
            if (week < 0) continue;
            var square = new Rectangle
            {
                Width = GithubCell, Height = GithubCell, RadiusX = 2.5, RadiusY = 2.5, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                ToolTip = Loc.T($"{d.Date:yyyy-MM-dd}：{d.Count} 次贡献", $"{d.Date:yyyy-MM-dd}: {d.Count} contributions"),
            };
            int level = d.Count > 0 ? Math.Max(1, d.Level) : d.Level;
            if (level == 0) { square.Fill = empty; square.Opacity = 0.1; } else square.Fill = GithubShades[Math.Clamp(level, 1, 4) - 1];
            Grid.SetColumn(square, week); Grid.SetRow(square, (int)d.Date.DayOfWeek);
            grid.Children.Add(square);
        }
        return grid;
    }

    private static FrameworkElement GithubAvatar(string user, PanelLook look)
    {
        var face = new Grid { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center };
        face.Children.Add(new Ellipse { Fill = UI.Brush("#3B9DBB") });
        face.Children.Add(UI.Centered(char.ToUpperInvariant(user[0]).ToString(), 12, "#FFFFFF", FontWeights.SemiBold));
        try
        {
            var image = new BitmapImage(new Uri($"https://github.com/{user}.png?size=64")) { CacheOption = BitmapCacheOption.OnLoad };
            face.Children.Add(new Ellipse { Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill } });
        }
        catch (Exception ex) when (ex is UriFormatException or NotSupportedException) { /* the initial stays */ }
        return face;
    }

    private FrameworkElement GithubKey(string glyph, string name, PanelLook look, Action click)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = glyph, FontFamily = Symbols, FontSize = 13, Foreground = UI.Brush(look.Tertiary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            Width = 26, Height = 26, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand, Template = PlayerKeyTemplate(), ToolTip = name,
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }
}
