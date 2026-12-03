using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DeckIsland.Core;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    // The Reminders page's settings live on Events and to-dos now (AgendaSettingsPage); a link to this id opens that page (ShowPageCore).
    internal const int RemindersSettingsPage = 21;

    // The "Alert sound" choice: silent, once or repeating.
    private UniformGrid ReminderSoundChoices()
    {
        var sounds = new UniformGrid { Columns = 3, Width = 270, HorizontalAlignment = HorizontalAlignment.Left };
        string[] names = [Loc.T("静音", "Silent"), Loc.T("一次", "Once"), Loc.T("重复", "Repeat")];
        for (int i = 0; i < names.Length; i++)
        {
            var sound = (ReminderSound)i;
            var choice = new RadioButton { Style = (Style)FindResource("SettingsSegment"), Content = names[i], IsChecked = S.ReminderSound == sound, GroupName = "ReminderSound",
                FontSize = 13, Padding = new Thickness(8, 7, 8, 7) };
            AutomationProperties.SetName(choice, Loc.T("提醒音效 ", "Alert sound ") + names[i]);
            choice.Checked += (_, _) => Change(s => s.ReminderSound = sound);
            sounds.Children.Add(choice);
        }
        return sounds;
    }

    private void ReminderSizeControls() => PageSizeControls(DeckPage.Reminders, Loc.T("提醒", "Reminders"));
}
