namespace DeckIsland.Core;

public static class ScreenshotFiles
{
    // Whether a file that appeared in the screenshot folder is a picture just taken. One that was copied there or that OneDrive
    // brought from another PC keeps the time it was written at.
    public static bool JustTaken(string path, DateTime writtenUtc, DateTime nowUtc) =>
        Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg"
        && (nowUtc - writtenUtc).Duration() < TimeSpan.FromSeconds(30);
}
