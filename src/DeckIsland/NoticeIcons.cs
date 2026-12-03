using System.IO;
using DeckIsland.Core.Notices;

namespace DeckIsland;

// The notices' application icons (ported from BrimDeck). step 4: the rest of NoticeIcons (the icon cache the island and the notices
// page draw from, its stored copies beside the saved notices) comes with IslandNotice; until then only the file checks are here.
internal static class NoticeIcons
{
    // An icon file named by a local path ("file:" references), read only through the checks below. The path must be absolute
    // here, also for references from saved notices, and the drive must be a local one: a mapped network drive would reach a
    // server as well.
    internal static byte[]? ReadLocal(string path)
    {
        if (!NoticeIntake.IsLocalWindowsPath(path)) return null;
        try { if (new DriveInfo(path[..1]).DriveType is not (DriveType.Fixed or DriveType.Removable)) return null; }
        catch (ArgumentException) { return null; }
        return ThroughLinks(path) ? null : ReadImageFile(path);
    }

    // Whether a folder on the way to the file is a link or junction; a folder link may lead to a network share. Folders are
    // looked at up to the drive's root, or up to root (a distribution's \\wsl.localhost share).
    private static bool ThroughLinks(string path, string? root = null)
    {
        try
        {
            int top = root?.Length ?? 3;
            for (var folder = Path.GetDirectoryName(Path.GetFullPath(path)); folder is not null && folder.TrimEnd('\\').Length > top; folder = Path.GetDirectoryName(folder))
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return true;
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return true; }
    }

    private static byte[]? ReadImageFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0 || info.Length > 2_000_000) return null;
            // A file without an extension (QQ keeps its avatars so) is taken only when it starts as a PNG, JPEG, GIF or BMP does.
            string extension = info.Extension.ToLowerInvariant();
            if (extension.Length > 0 && extension is not (".png" or ".ico" or ".jpg" or ".jpeg" or ".bmp")) return null;
            // Not through a link or junction, which could lead anywhere, a network share included.
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            var bytes = File.ReadAllBytes(path);
            return extension.Length > 0 || IsPicture(bytes) ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    private static bool IsPicture(byte[] bytes) => bytes is [0x89, (byte)'P', (byte)'N', (byte)'G', ..] or [0xFF, 0xD8, 0xFF, ..]
        or [(byte)'G', (byte)'I', (byte)'F', (byte)'8', ..] or [(byte)'B', (byte)'M', ..];

    // Removes the icons kept in a notices folder (keeping notices switched off, or the folder changed). Only files named as
    // StoredPath names them are touched; the icons folder goes too once it is empty.
    public static void DeleteStored(string folder)
    {
        var icons = Path.Combine(folder, "icons");
        try
        {
            // Not through a link: it would lead to a folder DeckIsland did not fill.
            if (!Directory.Exists(icons) || NoticeHistory.Linked(icons)) return;
            foreach (var file in Directory.EnumerateFiles(icons, "*.png"))
                if (Path.GetFileNameWithoutExtension(file) is { Length: 24 } name && name.All(Uri.IsHexDigit)) File.Delete(file);
            if (!Directory.EnumerateFileSystemEntries(icons).Any()) Directory.Delete(icons);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

}
