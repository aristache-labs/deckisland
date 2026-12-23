using System.Text.Json;
using DeckIsland.Core;

internal static class ScreenAndPictureTests
{
    public static void Run(string root, Action<string, bool> check)
    {
        foreach (var context in Enum.GetValues<ScreenContext>())
        {
            bool full = context is ScreenContext.Borderless or ScreenContext.Exclusive;
            check($"Opening, {context}: as usual", ScreenPolicy.Opening(context, false, 200, FullScreenOpen.AsUsual, 1000) == (false, 200, false));
            check($"Opening, {context}: hold only in full screen", ScreenPolicy.Opening(context, false, 200, FullScreenOpen.Hold, 1000) == (false, full ? 1000 : 200, full));
            check($"Opening, {context}: click only in full screen", ScreenPolicy.Opening(context, false, 200, FullScreenOpen.Click, 1000) == (full, 200, false));
            check($"Opening, {context}: click everywhere comes first", ScreenPolicy.Opening(context, true, 200, FullScreenOpen.Hold, 1000) == (true, 200, false));
        }
        check("Opening: a full-screen window counts with and without the foreground", ScreenPolicy.Filled(ScreenContext.BackgroundFullscreen, ScreenContext.Borderless) == ScreenContext.Borderless
            && ScreenPolicy.Filled(ScreenContext.BackgroundFullscreen, ScreenContext.Maximized) == ScreenContext.BackgroundFullscreen && ScreenPolicy.Filled(ScreenContext.Desktop, ScreenContext.Borderless) == ScreenContext.Desktop);
        check("Opening: a longer expand delay is kept over the hold", ScreenPolicy.Opening(ScreenContext.Exclusive, false, 1500, FullScreenOpen.Hold, 1000).DelayMs == 1500);
        var old = JsonSerializer.Deserialize<DeckSettings>("{}")!; old.Normalize();
        check("Full-screen opening: settings from before it open as usual", old.FullScreenOpen == FullScreenOpen.AsUsual && old.FullScreenHold == 1000);
        var wild = new DeckSettings { FullScreenOpen = (FullScreenOpen)9, FullScreenHold = 99999 }; wild.Normalize();
        check("Full-screen opening: values out of range are put right", wild.FullScreenOpen == FullScreenOpen.AsUsual && wild.FullScreenHold == DeckSettings.MaxFullScreenHold);

        check("Brightness: a device path is matched with its WMI name", DockBrightness.Same(@"\\?\DISPLAY#LEN4230#4&1690d0f4&0&UID8388688#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", @"DISPLAY\LEN4230\4&1690d0f4&0&UID8388688_0"));
        check("Brightness: another screen is not", !DockBrightness.Same(@"\\?\DISPLAY#DEL41DA#5&2f&0&UID4352#{e6f07b5f}", @"DISPLAY\LEN4230\4&1690d0f4&0&UID8388688_0") && !DockBrightness.Same(@"\\.\DISPLAY1", "x"));
        check("Brightness: each monitor has its own scale", DockBrightness.Percent(75, 100) == 75 && DockBrightness.Percent(128, 255) == 50 && DockBrightness.Percent(5, 0) is null && DockBrightness.Percent(9, 8) is null
            && DockBrightness.Raw(50, 255) == 128 && DockBrightness.Raw(140, 100) == 100 && DockBrightness.Raw(-1, 100) == 0);
        check("Brightness: screens of one name are numbered", DockBrightness.Names(["Dell", "Built-in display", "Dell"]).SequenceEqual(["Dell 1", "Built-in display", "Dell 2"]));

        var written = new List<int>();
        using var gate = new ManualResetEventSlim();
        using var first = new ManualResetEventSlim();
        using var last = new ManualResetEventSlim();
        var writer = new NewestWrite<int>(value => { lock (written) written.Add(value); first.Set(); gate.Wait(5000); if (value == 9) last.Set(); });
        writer.Send(1);
        first.Wait(5000);
        for (int value = 2; value <= 9; value++) writer.Send(value);
        gate.Set();
        bool ended = last.Wait(5000);
        check("Newest write: values sent during a write leave only the newest", ended && written.SequenceEqual([1, 9]));

        check("Picture text: lines are kept, spaces between Chinese characters are not", PictureText.Join(["你 好 世 界", " Bună ziua ", "a b"]) == $"你好世界{Environment.NewLine}Bună ziua{Environment.NewLine}a b");
        check("Picture QR: only http and https are links", PictureText.Kind("https://example.com/a?b=1") == PictureText.QrKind.Link && PictureText.Kind("http://example.com") == PictureText.QrKind.Link
            && PictureText.Kind("file:///C:/Windows/notepad.exe") == PictureText.QrKind.Text && PictureText.Kind("ms-settings:display") == PictureText.QrKind.Text && PictureText.Kind("WIFI:S:x;;") == PictureText.QrKind.Text);
        check("Picture QR: a sign-in key is a secret", PictureText.Kind("otpauth://totp/x?secret=ABC") == PictureText.QrKind.Secret && PictureText.Kind("otpauth-migration://offline?data=x") == PictureText.QrKind.Secret);
    }
}
