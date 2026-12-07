using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeckIsland.Core;

namespace ReadmeMedia;

internal sealed partial class Renderer
{
    private async Task ScreenTimeScene()
    {
        var today = DateTime.Today;
        var names = new[] { "Browser", "Editor", "Studio", "Notes", "Mail", "Files" };
        _settings.ScreenTimePage = true;
        _settings.ScreenTimeWidth = 740;
        _settings.ScreenTimeHeight = 340;
        _settings.ScreenTimePaths.Clear();
        _settings.ScreenTimeAppIds.Clear();
        _settings.TimeFormat = ClockTimeFormat.Hour24;
        for (int back = 0; back < 30; back++)
        {
            if (back is 5 or 12 or 21 or 27) continue;
            string key = ScreenTime.DayKey(today.AddDays(-back));
            if (back == 9) { _settings.ScreenTimeHistory[key] = new(); continue; }
            int[] minutes = [0, 0, 0, 0, 0, 0, 0, 14, 33, 47, 42, 30, 12, 21, 54, 41, 38, 22, 7, 0, 0, 0, 0, 0];
            var detail = new ScreenTimeExtra();
            int[] hours = new int[24];
            for (int hour = 0; hour < 24; hour++)
            {
                if (minutes[hour] == 0 || back == 0 && hour > 12) continue;
                int scale = back is 0 or 1 ? 100 : 28 + (back * 37) % 79;
                int seconds = minutes[hour] * 60 * scale / 100;
                hours[hour] = seconds;
                foreach (var (index, share) in new[] { (hour % 3, 5), ((hour + 1) % 3, 3), (3 + hour % 3, 2) })
                {
                    if (!detail.AppHours.TryGetValue(names[index], out var series)) detail.AppHours[names[index]] = series = [.. new int[24]];
                    series[hour] = seconds * share / 10;
                }
            }
            var daily = detail.AppHours.ToDictionary(app => app.Key, app => app.Value.Sum());
            if (back == 0)
            {
                _settings.ScreenTimeDate = key;
                _settings.ScreenTimeApps = daily;
                _settings.ScreenTimeHours = [.. hours];
            }
            else _settings.ScreenTimeHistory[key] = new() { Apps = daily, Hours = back == 3 ? [] : [.. hours] };
            if (back is not (2 or 3)) _settings.ScreenTimeDetails[key] = detail;
        }

        var theme = Type.GetType("DeckIsland.PanelTheme, DeckIsland.UI")!;
        _deck.SetExpanded(true, true);
        foreach (var (id, label) in new[] { (PanelThemes.Dark, "dark"), (PanelThemes.GlassDark, "liquid-glass") })
        {
            _settings.PanelTheme = id;
            _settings.GlassTransparency = 45;
            theme.GetMethod("Use", Program.Any)!.Invoke(null, [_settings, false, false]);
            Refresh();
            SelectPage(DeckPage.ScreenTime);
            await Settle();
            if (label != "dark") await Press(DaysSegment(), "30 days");
            Require(Buttons().Count() == 30, "30 daily columns on open");
            var todayBar = Buttons().Single(button => Name(button).StartsWith(today.ToString("D", Loc.Culture), StringComparison.Ordinal));
            todayBar.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, null, todayBar)
                { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
            Require(HasText(Name(todayBar)) && Name(todayBar).EndsWith("In progress", StringComparison.Ordinal),
                "focusing today exposes the exact duration and partial status");
            todayBar.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, todayBar, null)
                { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            await SaveScreenTime($"screen-time-{label}-30-days");
            await Press(DaysSegment(), "Week");
            Require(Buttons().Count() == 7, "seven daily columns in Week");
            if (label == "dark") await SaveScreenTime("screen-time-dark-week");
            await Press(Buttons(), today.AddDays(-1).ToString("D", Loc.Culture));
            Require(HasText("Activity by hour") && HasText("Full day"), "selecting a Week bar opens its Day chart and full-day list");
            Require(HasText("Tracked minutes per hour") && Nodes().OfType<TextBlock>().Any(label => label.Text.Contains("prior 7-day average"))
                && !Nodes().Any(node => node.GetType().Name == "ShareBar"), "completed Day shows its comparison with duration-only full-day rows");
            await SaveScreenTime($"screen-time-{label}-day");
            await Press(Buttons(), "09:00–10:00");
            Require(HasText("09:00–10:00") && HasText("Show full day"), "hour selection filters the app list");
            Require(HasText("Share of 47 min tracked") && HasText("23 min 30 s") && HasText("Studio")
                && Nodes().Count(node => node.GetType().Name == "ShareBar") == 3,
                "selected-hour bars use the recorded subtotal and group the remaining apps");
            await SaveScreenTime($"screen-time-{label}-hour");
            await Press(Buttons(), "Show full day");
            Require(HasText("Full day") && !HasText("Show full day"), "hour reset restores the full day");
            await Press(Buttons(), "Next day");
            Require(HasText("Today  ·  In progress") && Buttons().Single(button => Name(button) == "Next day").IsEnabled == false,
                "today is labeled partial and has no next day");
            Require(!Nodes().OfType<TextBlock>().Any(label => label.Text.Contains("prior 7-day average")), "partial today has no comparison");
            await Press(Buttons(), "Previous day");
            await Press(Buttons(), "Previous day");
            Require(HasText("Combined hourly totals") && !Buttons().Any(button => Name(button).Contains("–")), "combined hours are unfiltered");
            await Press(Buttons(), "Previous day");
            Require(HasText("Hourly data is unavailable for this date."), "legacy day with only app totals has no chart");
            await Press(DaysSegment(), "Week");
            await Press(Buttons(), today.AddDays(-5).ToString("D", Loc.Culture));
            Require(HasText("No Screen Time recorded for this date."), "a missing date opens its empty Day view");
        }
        _settings.ScreenTimeDate = "";
        _settings.ScreenTimeApps.Clear();
        _settings.ScreenTimeHours.Clear();
        _settings.ScreenTimeHistory.Clear();
        _settings.ScreenTimeDetails.Clear();
        await Press(DaysSegment(), "30 days");
        Require(HasText("No Screen Time recorded in this range"), "empty history has its own state");
        await Press(Buttons(), today.AddDays(-29).ToString("D", Loc.Culture));
        Require(!Buttons().Single(button => Name(button) == "Previous day").IsEnabled, "oldest date has no previous day");
        Console.WriteLine("Screen Time interaction checks passed.");

        IEnumerable<DependencyObject> Nodes() => Descendants((Grid)_deck.FindName("ScreenTimeContent")!);
        IEnumerable<ButtonBase> DaysSegment() => Nodes().OfType<RadioButton>();
        IEnumerable<ButtonBase> Buttons() => Nodes().OfType<Button>().Where(button => Name(button).Length > 0);
        bool HasText(string text) => Nodes().OfType<TextBlock>().Any(label => label.Text == text);
        static string Name(DependencyObject node) => AutomationProperties.GetName(node);
        async Task Press(IEnumerable<ButtonBase> buttons, string name)
        {
            var button = buttons.Single(button => Name(button).StartsWith(name, StringComparison.Ordinal));
            Require(button.IsEnabled, $"{name} is enabled");
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Settle();
        }
        static void Require(bool passed, string check)
        {
            if (!passed) throw new InvalidOperationException($"Screen Time check failed: {check}");
        }
    }

    private async Task SaveScreenTime(string name)
    {
        await Settle();
        const double scale = 2, pad = 12;
        var island = (FrameworkElement)_deck.FindName("Island")!;
        var origin = island.TranslatePoint(new Point(), _stage);
        var frame = Capture(scale);
        double width = island.ActualWidth + 2 * pad, height = island.ActualHeight + pad;
        // The native Glass backdrop is a separate window. Composite the WPF capture over an invented backdrop.
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            var background = new LinearGradientBrush(Color.FromRgb(32, 46, 59), Color.FromRgb(49, 39, 61), 26);
            draw.DrawRectangle(background, null, new Rect(0, 0, width, height));
            draw.DrawImage(frame, new Rect(pad - origin.X, -origin.Y, frame.PixelWidth / scale, frame.PixelHeight / scale));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        Write(bitmap, Path.Combine(output, name + ".png"));
        Console.WriteLine(name);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
