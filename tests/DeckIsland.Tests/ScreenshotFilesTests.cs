using DeckIsland.Core;

internal static class ScreenshotFilesTests
{
    public static void Run(Action<string, bool> check)
    {
        var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        check("Screenshots: a picture just written counts", ScreenshotFiles.JustTaken(@"C:\s\Screenshot (1).png", now.AddSeconds(-2), now) && ScreenshotFiles.JustTaken(@"C:\s\a.JPG", now, now));
        check("Screenshots: an older picture brought into the folder does not", !ScreenshotFiles.JustTaken(@"C:\s\a.png", now.AddMinutes(-5), now));
        check("Screenshots: other files do not", !ScreenshotFiles.JustTaken(@"C:\s\a.tmp", now, now) && !ScreenshotFiles.JustTaken(@"C:\s\a.mp4", now, now));
    }
}
