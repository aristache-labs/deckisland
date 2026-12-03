// Input methods (ported from BrimDeck): TSF profiles, the native adapter's ABI, the shortcut hook and the two modes, on this machine.
using DeckIsland;
using DeckIsland.Core;
using DeckIsland.Native;

internal static class InputMethodChecks
{
    internal static void Run(Action<string, bool> check)
    {
        Profiles(check);
        Shortcuts(check);
        Modes(check);
    }

    private static void Profiles(Action<string, bool> check)
    {
        using var profiles = new InputMethodProfiles();
        var installed = profiles.Enumerate();
        check("TSF enumerates named profiles", installed.Count > 0 && installed.All(p => p.Id.Length > 0 && p.Name.Length > 0));
        check("TSF profile identities are unique", installed.DistinctBy(p => p.Id).Count() == installed.Count);
        check("TSF profiles retain language and service identities", installed.Where(p => p.Type == 1).All(p => p.Language != 0 && p.ClassId != Guid.Empty && p.ProfileId != Guid.Empty));
        check("native input-method adapter is included", TargetInputMethod.Available);
        check("native request ABI matches the C++ adapter", TargetInputMethod.RequestSize == 136);
        check("invalid target is rejected without activation", !TargetInputMethod.Read(default).Confirmed);
    }

    private static void Shortcuts(Action<string, bool> check)
    {
        check("input shortcut maps Win Space to native keys", InputMethodGesture.TryParse("Win+Space", out var win, out _) && win == new InputMethodBinding(HotkeyModifiers.Win, 0x20));
        check("input shortcut maps Ctrl Shift as a modifier chord", InputMethodGesture.TryParse("Shift+Control", out var chord, out string text)
            && text == "Ctrl+Shift" && chord == new InputMethodBinding(HotkeyModifiers.Ctrl, 0xA0));
        check("input shortcut maps multi-modifier keys", InputMethodGesture.TryParse("Control+Shift+k", out var multi, out text)
            && multi == new InputMethodBinding(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x4B) && text == "Ctrl+Shift+K");
        check("input shortcut rejects typing and undefined key names", !InputMethodGesture.TryParse("Shift+Space", out _, out _)
            && !InputMethodGesture.TryParse("Ctrl+NotAKey", out _, out _) && !InputMethodGesture.TryParse("F9", out _, out _));
        check("input shortcut rejects Windows security and window-management chords", new[] { "Win+L", "Ctrl+Alt+Delete", "Ctrl+Shift+Escape", "Alt+Tab", "Alt+F4" }.All(t => !InputMethodGesture.TryParse(t, out _, out _)));
        check("recorded virtual keys reuse canonical gesture names", InputMethodGesture.Recorded(new(true, HotkeyModifiers.Ctrl, 0x20)) == "Ctrl+Space");
        using var shortcut = new InputMethodShortcut(win, _ => { }, () => { });
        check("input shortcut starts on a dedicated keyboard thread", shortcut.Running && shortcut.Error is null);
        shortcut.Arm(null); // No input is intercepted by this smoke check.
        shortcut.Dispose();
        check("input shortcut releases its hook and accepts repeated disposal", !shortcut.Running);
    }

    private static void Modes(Action<string, bool> check)
    {
        using var controller = new InputMethodController(action => action(), _ => false);
        controller.RefreshAsync().GetAwaiter().GetResult();
        var profile = controller.Installed.First();
        var settings = new InputMethodSettings { Enabled = true, Shortcut = "Ctrl+Space", Profiles = [new() { Id = profile.Id, Name = profile.Name }] };
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var shortcutField = typeof(InputMethodController).GetField("_shortcut", flags)!;
        controller.Configure(settings);
        var shortcut = (InputMethodShortcut?)shortcutField.GetValue(controller);
        check("control mode starts its own shortcut service", shortcut is { Running: true });
        settings.Mode = InputMethodMode.Notify; settings.Shortcut = ""; settings.Profiles.Clear();
        controller.Configure(settings, conflict: true);
        check("notify mode releases the previous keyboard hook", shortcut?.Running == false && shortcutField.GetValue(controller) is null);
        check("notify mode works without a shortcut or cycle participants", controller.Problem is null);
        int selections = 0; controller.Started += _ => selections++;
        typeof(InputMethodController).GetMethod("Handle", flags)!.Invoke(controller, [new InputMethodKeyEvent(1, default, new(Next: true, Begin: true))]);
        check("notify mode ignores queued control-mode shortcut intents", selections == 0);
        controller.Tick();
        check("notify observation never recreates a keyboard shortcut", shortcutField.GetValue(controller) is null);
    }
}
