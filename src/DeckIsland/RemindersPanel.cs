using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

public partial class MainWindow
{
    private Button? _reminderAlertSnooze;
    internal Guid? ReminderAlertId { get; private set; }
    internal bool CanShowReminder => IsVisible && !IsSuppressed && !DisplayPower.Off && !_preview;

    private void InitializeReminders()
    {
        _app.RemindersChanged += ReminderChanged;
        Closed += (_, _) => _app.RemindersChanged -= ReminderChanged;
    }

    internal bool ShowReminderAlert(Reminder item)
    {
        if (!CanShowReminder || _poweringOff) return false;

        var accent = UI.Brush(Look.Hex("accent"));
        var bell = new Path
        {
            Data = Geometry.Parse("M 4,16 C 7,13 6,12 6,9 A 6,6 0 0 1 18,9 C 18,12 17,13 20,16 Z M 10,20 A 2,2 0 0 0 14,20"),
            Stroke = accent, StrokeThickness = 1.6, Stretch = Stretch.Uniform, Width = 21, Height = 21,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var bellBackground = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(12),
            Background = UI.Brush(Look.Hex("fillSelected")), Child = bell,
            Margin = new Thickness(0, 0, 12, 0)
        };
        var title = WeatherText(item.Title, 18);
        title.FontWeight = FontWeights.SemiBold;
        title.ToolTip = item.Title;
        var time = WeatherText($"{Loc.T("提醒", "Reminder")} · {item.Due.ToLocalTime().ToString(Settings.TimePattern, Loc.Culture)}", 13);
        time.Foreground = UI.Brush(Look.Secondary);
        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, time } };

        Button ActionButton(string label, bool snooze)
        {
            var button = ReminderButton(label, () => _app.AnswerReminder(item.Id, snooze));
            button.Height = 34;
            button.Padding = new Thickness(12, 0, 12, 0);
            button.FontSize = 13;
            button.Background = snooze ? UI.Brush(Look.Hex("fillSelected")) : accent;
            button.Foreground = UI.Brush(Look.Hex(snooze ? "textPrimary" : "onAccent"));
            return button;
        }
        _reminderAlertSnooze = ActionButton(Loc.T("推迟 10 分钟", "Snooze 10 min"), snooze: true);
        var done = ActionButton(Loc.T("完成", "Done"), snooze: false);
        done.Margin = new Thickness(0);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0), Children = { _reminderAlertSnooze, done }
        };
        var content = new DockPanel { Margin = new Thickness(16, 0, 16, 0), Children = { bellBackground, buttons, details } };
        DockPanel.SetDock(buttons, System.Windows.Controls.Dock.Right);
        AutomationProperties.SetName(content, $"{time.Text} · {item.Title}");
        AutomationProperties.SetLiveSetting(content, AutomationLiveSetting.Assertive);
        ReminderAlertContent.Child = content;
        ReminderAlertId = item.Id;
        _handover.Drop();
        _hover.Stop();
        _leave.Stop();
        WatchOutsidePress(false);
        SetExpanded(true);
        if (IsActive) _reminderAlertSnooze.Focus();
        return _expanded;
    }

    private void ClearReminderAlert()
    {
        if (ReminderAlertId is null) return;
        ReminderAlertId = null;
        _reminderAlertSnooze = null;
        ReminderAlertContent.Child = null;
    }

    private void ReminderChanged()
    {
        if (ReminderAlertId is { } id && !_app.OrderedReminders.Any(item => item.Id == id && item.Due <= DateTimeOffset.Now))
            SetExpanded(false);
    }

    private Button ReminderButton(string label, Action action)
    {
        var button = new Button { Content = label, Style = (Style)FindResource("PanelOutlineButton"), Margin = new Thickness(0, 0, 5, 0) };
        button.Click += (_, _) => action();
        return button;
    }
}
