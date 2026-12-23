// Module command shortcuts on the shortcuts page: ported from BrimDeck (MoFeng2223/BrimDeck).
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Modules;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    // The plugin commands, one row each. A command has exactly one entry point — its global shortcut — so the row is just a
    // shortcut box, like the built-in rows. A command of a stopped module keeps its binding but has no row, since the module
    // offers nothing to bind while it is off.
    private void CommandHotkeys()
    {
        var commands = _app.ModuleCommands();
        if (commands.Count == 0) return;
        foreach (var plugin in commands.GroupBy(entry => entry.ModuleId))
        {
            string name = _app.Modules.Modules.FirstOrDefault(module => module.Id == plugin.Key) is { } found ? ModuleName(found) : plugin.Key;
            SectionTitle(name,
                help: () => Loc.T("快捷键默认未绑定；与内置快捷键或其他命令重复时不会生效。停用插件后绑定会保留。",
                    "Shortcuts are unbound by default and do not take a combination another shortcut or command has. Bindings are kept when the plugin is disabled."));
            Group([.. plugin.Select(entry => CommandHotkeyRow(entry))]);
            var group = (FrameworkElement)Target.Children[Target.Children.Count - 1];
            AutomationProperties.SetAutomationId(group, "module-hotkeys-" + plugin.Key);
            AutomationProperties.SetName(group, name);
        }
    }

    private FrameworkElement CommandHotkeyRow(Contribution<DeckIsland.Modules.IModuleCommand> entry)
    {
        string title = App.CommandName(entry);
        var descriptor = entry.Value.Descriptor;
        string? help = (descriptor.Description, descriptor.DescriptionEn) switch
        {
            ({ Length: > 0 } zh, { Length: > 0 } en) => Loc.T(zh, en),
            ({ Length: > 0 } zh, _) => zh,
            (_, { Length: > 0 } en) => en,
            _ => null
        };
        return CommandBox(entry.Id, title, help);
    }

    // A command's shortcut box. It records exactly as a built-in one does (same template, suspension, clash check and status
    // messages) but reads and writes the command's binding.
    private FrameworkElement CommandBox(string commandId, string title, string? help)
    {
        string waiting = Loc.T("请按下组合键…", "Press a combination…");
        var (control, box, chrome, text, clear, note) = HotkeyControl(title, title);

        bool recording = false, swallowKeyUp = false;
        void Note(string message) { note.Text = message; note.ToolTip = message.Length > 0 ? message : null; note.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
        void Show()
        {
            string saved = S.ModuleHotkey(commandId);
            text.Text = recording ? waiting : saved.Length == 0 ? Loc.T("未设置", "Not set") : HotkeyDisplay(saved);
            text.Foreground = UI.Brush(recording ? TextSecondary : saved.Length == 0 ? TextTertiary : TextPrimary);
            box.ToolTip = !recording && saved.Length > 0 ? HotkeyDisplay(saved) : null;
            chrome.BorderBrush = UI.Brush(recording ? _palette.Accent : _palette.InputBorder);
            clear.IsEnabled = saved.Length > 0;
            if (!recording) Note(CommandProblem(commandId, saved));
            AutomationProperties.SetHelpText(box, (saved.Length == 0 ? Loc.T("未设置。", "Not set. ") : HotkeyDisplay(saved) + Loc.T("。", ". ")) + help ?? "");
        }
        Action stop = null!;
        var recordTimeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        void Start()
        {
            if (recording) return;
            _stopHotkeyRecording?.Invoke();
            recording = true; _stopHotkeyRecording = stop;
            SuspendAppHotkeys();
            box.Focus(); Note(""); Show();
            recordTimeout.Start();
        }
        stop = () =>
        {
            if (!recording) return;
            recording = false;
            recordTimeout.Stop();
            if (_stopHotkeyRecording == stop) _stopHotkeyRecording = null;
            // Resuming registers again from the settings, including a command just recorded.
            ResumeAppHotkeys();
            Show();
        };
        recordTimeout.Tick += (_, _) => stop();
        EventHandler deactivated = (_, _) => stop();
        box.Click += (_, _) => { if (!recording) Start(); };
        // Saves a recorded combination unless a built-in shortcut or another command has it; returns whether it was saved.
        bool Save(string gesture)
        {
            if (CommandClash(commandId, gesture) is { Length: > 0 } clash)
            {
                Note(clash);
                text.Text = waiting; text.Foreground = UI.Brush(TextSecondary);
                return false;
            }
            Change(s => s.SetModuleHotkey(commandId, gesture));
            return true;
        }
        box.PreviewKeyDown += (_, e) =>
        {
            if (!recording) return;
            var key = HotkeyGesture.KeyOf(e);
            if (key is Key.None or Key.ImeProcessed or Key.DeadCharProcessed) return;
            e.Handled = true;
            var modifiers = CurrentModifiers();
            if (IsModifierKey(key)) { text.Text = ModifierDisplay(modifiers) + "+…"; text.Foreground = UI.Brush(TextPrimary); return; }
            if (IsCharacterKey(key) && (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
            {
                Note(Loc.T("字母、数字等按键需要搭配 Ctrl、Alt 或 Win。", "Letter, digit and other character keys need Ctrl, Alt or Win."));
                text.Text = waiting; text.Foreground = UI.Brush(TextSecondary);
                return;
            }
            string gesture = FormatHotkey(modifiers, key);
            if (gesture.Length == 0)
            {
                Note(Loc.T("请同时按住 Ctrl、Alt、Shift 或 Win；F1–F24 可以单独使用。", "Hold Ctrl, Alt, Shift or Win as well; F1–F24 can be used alone."));
                text.Text = waiting; text.Foreground = UI.Brush(TextSecondary);
                return;
            }
            if (Save(gesture)) { swallowKeyUp = true; stop(); }
        };
        box.PreviewKeyUp += (_, e) =>
        {
            if (!recording && !swallowKeyUp) return;
            e.Handled = true;
            var key = HotkeyGesture.KeyOf(e);
            if (!recording && !IsModifierKey(key)) swallowKeyUp = false;
            if (recording && IsModifierKey(key))
            {
                var modifiers = CurrentModifiers();
                text.Text = modifiers == ModifierKeys.None ? waiting : ModifierDisplay(modifiers) + "+…";
            }
        };
        box.LostKeyboardFocus += (_, _) => { swallowKeyUp = false; stop(); };
        clear.Click += (_, _) => { stop(); Change(s => s.SetModuleHotkey(commandId, "")); Note(""); Show(); };

        var row = Row(title, control, help: help is null ? null : () => help);
        Action refresh = () => { if (!recording) Show(); };
        row.Loaded += (_, _) => { Deactivated += deactivated; if (_hotkeyRows.Add(refresh) && _hotkeyRows.Count == 1) WatchAppHotkeys(true); Show(); };
        row.Unloaded += (_, _) => { Deactivated -= deactivated; stop(); if (_hotkeyRows.Remove(refresh) && _hotkeyRows.Count == 0) WatchAppHotkeys(false); };
        Show();
        return row;
    }

    // How a clash message names a command.
    private static string CommandHotkeyName(Contribution<DeckIsland.Modules.IModuleCommand> entry) => "“" + App.CommandName(entry) + "”";

    // What stands in the way of binding this combination to this command, or "" when nothing does. A built-in shortcut always
    // wins: taking its combination would make one of the two stop working with no way to say which.
    private string CommandClash(string commandId, string gesture)
    {
        foreach (var kind in Enum.GetValues<HotkeyKind>())
            if (HotkeyText.Normalize(S.Hotkey(kind)) is { Length: > 0 } builtInText && HotkeyText.Overlap(gesture, builtInText))
                return Loc.T("与" + HotkeyName(kind) + "重复，请换一个组合键。", "This is already " + HotkeyName(kind) + ". Choose another combination.");
        if (_app.ModuleCommands().FirstOrDefault(entry => entry.Id != commandId && HotkeyText.Overlap(gesture, S.ModuleHotkey(entry.Id))) is { } other)
            return Loc.T("与" + CommandHotkeyName(other) + "重复，请换一个组合键。", "This is already " + CommandHotkeyName(other) + ". Choose another combination.");
        return "";
    }

    // Why a saved command shortcut is not active, or "" when nothing is wrong with it.
    private string CommandProblem(string commandId, string saved)
    {
        if (saved.Length == 0) return "";
        if (CommandClash(commandId, saved) is { Length: > 0 } clash) return clash;
        return _app.CommandHotkeyStatus(commandId) switch
        {
            HotkeyStatus.InUse => Loc.T("这个组合键已被其他程序占用，未能生效。", "Another program already uses this combination, so it is not active."),
            HotkeyStatus.Invalid => Loc.T("无法识别这个组合键，请重新录制。", "This combination is not recognized. Record it again."),
            HotkeyStatus.Duplicate => Loc.T("被前面的命令占用，未能生效。", "An earlier command took this combination, so it is not active."),
            _ => ""
        };
    }
}
