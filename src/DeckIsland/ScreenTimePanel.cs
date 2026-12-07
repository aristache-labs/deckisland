using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

public partial class MainWindow
{
    internal static string ScreenTimeTitle => Loc.T("屏幕使用时间", "Screen Time");
    private readonly ScreenTimeViewState _screenTime = new();
    private DispatcherTimer? _screenTimeTimer;

    private void ScreenTimePage_Click(object sender, RoutedEventArgs e) => SelectPage(DeckPage.ScreenTime);

    private void RenderScreenTime()
    {
        foreach (var page in DeckPages.Order)
            if (page != DeckPage.ScreenTime) PageContent(page).Visibility = Visibility.Collapsed;
        ModelToolbar.Visibility = ApplicationPages.Visibility = Visibility.Collapsed;
        if (!double.IsFinite(ContentCanvas.Height)) return;
        var header = PanelHeader.For(ToolbarFor(ContentCanvas.Height), 18);
        ApplyHeader(header);
        ShowHeaderPin(header);
        ScreenTimeContent.Margin = new Thickness(header.Side, 0, header.Side, MonitorBottom(ContentCanvas.Height));
        if (_screenTimeTimer is null)
        {
            _screenTimeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _screenTimeTimer.Tick += (_, _) =>
            {
                if (_expanded && CurrentPage == DeckPage.ScreenTime && IsVisible) RefreshScreenTime();
                else _screenTimeTimer.Stop();
            };
        }
        _screenTimeTimer.Start();
        RefreshScreenTime(force: true);
    }

    private void RefreshScreenTime(bool force = false)
    {
        var settings = _app.Settings;
        if (!force && (ScreenTimeContent.IsKeyboardFocusWithin || ScreenTimeContent.IsMouseOver)) return;
        if (ScreenTimeContent.Children.OfType<ScreenTimeView>().FirstOrDefault() is { } view)
            view.Refresh(settings, DateTime.Now, Look);
        else
            ScreenTimeContent.Children.Add(new ScreenTimeView(_screenTime, settings, DateTime.Now, Look, App.ScreenTimeIcon));
    }
}

// Today's screen time in the collapsed row: an hourglass in the accent colour and the total ("4m"). Opened from it, the panel
// opens on the Screen Time page (ApplyDefaultMusicPage).
public partial class MainWindow
{
    private FrameworkElement? _compactScreenTime;
    // The collapsed figures beside a mark (the weather's degrees, the screen time): a little larger than the row's other text, so the
    // figure stands about as tall as its mark.
    private const double CompactFigureSize = 12.5;

    // Moves a figure so the middle of its digits sits on its line's middle, level with the mark beside it: a text's box also keeps
    // room for descenders that digits do not have, which left them looking off centre.
    private static void CenterDigits(TextBlock text, double pixelsPerDip)
    {
        var face = new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch);
        var formatted = new FormattedText(text.Text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, text.FontSize, Brushes.Black, pixelsPerDip);
        double shift = formatted.Height / 2 - (formatted.Baseline - face.CapsHeight * text.FontSize / 2);
        text.RenderTransform = new TranslateTransform(0, Math.Round(shift * pixelsPerDip) / pixelsPerDip);
    }
    // The collapsed clock follows the ring style as the row's text does: as it is with nested rings, smaller by the same share as the
    // text with single ones (CollapsedTextSize: 11.5 against 13).
    private double CompactClockScale(double scale) => Settings.QuotaRingStyle == QuotaRingStyle.Nested ? scale
        : scale * CompactMusicLayout.CollapsedTextSize(QuotaRingStyle.Single, 1) / CompactMusicLayout.CollapsedTextSize(QuotaRingStyle.Nested, 1);

    private FrameworkElement? CompactScreenTime(double scale, bool vertical = false)
    {
        _compactScreenTime = null;
        if (!Settings.ShowsScreenTime(EffectiveStyle)) return null;
        var s = _app.Settings;
        int total = ScreenTime.Total(ScreenTime.Today(s.ScreenTimeDate, s.ScreenTimeApps, DateTime.Now));
        var text = WeatherText(ScreenTime.Duration(total), CompactMusicLayout.CollapsedTextSize(Settings.QuotaRingStyle, scale, CompactFigureSize));
        // The panel's regular face, as the system readings beside it are drawn (MonitorDraw), not the window's heavier one.
        var face = Fonts.Face(UiFontRole.Panel); text.FontFamily = face.FontFamily; text.FontWeight = FontWeights.Normal;
        if (!vertical) CenterDigits(text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        // A little smaller than the weather's mark: the hourglass fills its box where the weather marks leave air around them.
        double size = Settings.QuotaRingStyle == QuotaRingStyle.Nested ? CompactMusicLayout.Whole(CompactMusicLayout.StatusRingSize(Settings.QuotaRingStyle, scale) * .78) : Math.Round(12 * scale);
        var mark = MonitorIcons.Icon("hourglass", size, UI.Brush(Look.Accent));
        mark.Margin = vertical ? new Thickness(0, 0, 0, 2 * scale) : new Thickness(0, 0, 4 * scale, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        var content = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Children = { mark, text } };
        if (vertical) mark.HorizontalAlignment = text.HorizontalAlignment = HorizontalAlignment.Center;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        content.Width = Math.Ceiling(content.DesiredSize.Width + 2 * scale);
        content.Height = Math.Ceiling(content.DesiredSize.Height);
        AutomationProperties.SetName(content, ScreenTimeTitle + " · " + ScreenTime.Duration(total));
        _compactScreenTime = content;
        return content;
    }

    private bool PointerOnScreenTime()
    {
        if (_compactScreenTime is not { IsVisible: true } part || PresentationSource.FromVisual(part) is null) return false;
        var rect = new Rect(part.PointToScreen(new Point()), part.PointToScreen(new Point(part.ActualWidth, part.ActualHeight)));
        rect.Inflate(4, 6);
        return rect.Contains(Native.WindowsHost.Cursor());
    }

    // Today's total passed another minute (App.ScreenTime): a collapsed row that shows it is built again; an open page refreshes.
    internal void ScreenTimeMinuteChanged()
    {
        if (!_expanded && Settings.ShowsScreenTime(EffectiveStyle)) RenderCompact();
        else if (_expanded && CurrentPage == DeckPage.ScreenTime) RefreshScreenTime();
    }
}
