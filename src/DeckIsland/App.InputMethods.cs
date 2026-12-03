// Input methods: ported from BrimDeck (MoFeng2223/BrimDeck), adapted to DeckIsland.
// While the shortcut is held the vertical list floats over the island's display (InputMethodSelector); the chosen or noticed
// input method then shows for 650 ms as the island's own readout (ShowHud), the capsule BrimDeck draws in its transient notice.
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

public partial class App
{
    private const string InputMethodHudKey = "inputmethod";
    private static readonly TimeSpan InputMethodResultHold = TimeSpan.FromMilliseconds(650);
    internal InputMethodController InputMethods { get; private set; } = null!;
    private readonly DispatcherTimer _inputMethodWatch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private MainWindow? _inputMethodDeck;
    private InputMethodSelector? _inputMethodSelector;

    private void InitializeInputMethods()
    {
        InputMethods = new(action => Dispatcher.BeginInvoke(DispatcherPriority.Input, action), target => InputMethodPanel(target)?.CanPresentInputMethods == true);
        InputMethods.Started += target =>
        {
            var deck = InputMethodPanel(target);
            if (_inputMethodDeck != deck) _inputMethodSelector?.Dismiss();
            _inputMethodDeck = deck; ClearHud(InputMethodHudKey);
        };
        InputMethods.Selecting += (target, cycle) =>
        {
            var deck = InputMethodPanel(target);
            if (deck?.CanPresentInputMethods != true) return;
            _inputMethodDeck = deck;
            _inputMethodSelector ??= new InputMethodSelector();
            _inputMethodSelector.Present(cycle, deck, InputMethodGesture.Hint(InputMethods.Shortcut));
        };
        InputMethods.Released += () => _inputMethodSelector?.Dismiss();
        InputMethods.Finished += (name, success) => { if (_inputMethodDeck?.CanPresentInputMethods == true) ShowInputMethodResult(name, success); };
        InputMethods.Notified += (target, profile) =>
        {
            var deck = InputMethodPanel(target);
            if (deck?.CanPresentInputMethods != true || deck.IsExpanded) return;
            _inputMethodDeck = deck; ShowInputMethodResult(profile.Name, true);
        };
        InputMethods.ResetPresentation += () => { ClearInputMethodPresentation(); _inputMethodDeck = null; };
        _inputMethodWatch.Tick += (_, _) => InputMethods.Tick();
        ConfigureInputMethods();
        _inputMethodWatch.Start();
        Microsoft.Win32.SystemEvents.SessionSwitch += InputMethodSessionChanged;
    }

    private void ShowInputMethodResult(string name, bool success) =>
        ShowHud(new HudMessage(InputMethodHudKey, success ? HudIcon.Insert : HudIcon.Cancel, name, Hold: InputMethodResultHold, Label: Loc.T("输入法", "Input method")));

    private void ClearInputMethodPresentation()
    {
        _inputMethodSelector?.Dismiss();
        ClearHud(InputMethodHudKey);
    }

    private void ConfigureInputMethods() => InputMethods.Configure(Settings.InputMethods,
        HotkeyText.Same(Settings.InputMethods.Shortcut, Settings.HideHotkey)
        || HotkeyText.Same(Settings.InputMethods.Shortcut, Settings.ExpandHotkey));

    private MainWindow? InputMethodPanel(InputMethodTarget target)
    {
        if (Exiting || UserHidden || target.Process == Environment.ProcessId || target.Window == 0) return null;
        var monitor = TargetInputMethod.Monitor(target);
        return Decks.FirstOrDefault(d => d.HotkeyMonitor == monitor) ?? Deck;
    }

    private void InputMethodSessionChanged(object sender, Microsoft.Win32.SessionSwitchEventArgs args)
    { if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(() => { InputMethods.Suspend(); ClearInputMethodPresentation(); }); }

    private void DisposeInputMethods()
    {
        _inputMethodWatch.Stop();
        Microsoft.Win32.SystemEvents.SessionSwitch -= InputMethodSessionChanged;
        InputMethods?.Dispose();
        _inputMethodSelector?.Close(); _inputMethodSelector = null;
    }
}
