namespace DeckIsland.Core;

public sealed record FolderSize(string Path, string Name, long Bytes);

/// <summary>What a scan found in a folder: its largest folders, everything in it, and how many folders could not be read.</summary>
public sealed record FolderScan(string Root, IReadOnlyList<FolderSize> Largest, long Bytes, int Unreadable);

// How much each folder in a folder holds. Read only: it goes by the names, sizes and attributes Windows lists, and opens no file.
// Approximate: a file under two names (a hard link) counts twice, and compressed ones count in full.
public static class FolderSizes
{
    public const int Shown = 10;
    // Offline, recall on open and recall on data access: a file kept online only, which takes no room here and must not be downloaded.
    private const FileAttributes OnlineOnly = (FileAttributes)(0x1000 | 0x40000 | 0x400000);
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false, ReturnSpecialDirectories = false };

    private readonly record struct Entry(string Path, long Bytes, FileAttributes Attributes);

    /// <summary>Adds up a folder. progress: folders read so far.</summary>
    public static FolderScan Scan(string root, Action<int>? progress, CancellationToken cancel)
    {
        int read = 0, unreadable = 0;
        long here = 0;
        var pending = new Stack<string>();
        // One folder's own files; the folders in it wait on the stack.
        long Read(string folder)
        {
            cancel.ThrowIfCancellationRequested();
            long bytes = 0;
            try
            {
                foreach (var entry in new System.IO.Enumeration.FileSystemEnumerable<Entry>(folder,
                    (ref System.IO.Enumeration.FileSystemEntry e) => new(e.IsDirectory ? e.ToFullPath() : "", e.IsDirectory ? 0 : e.Length, e.Attributes), Everything))
                {
                    cancel.ThrowIfCancellationRequested();
                    if ((entry.Attributes & OnlineOnly) != 0) continue;
                    if ((entry.Attributes & FileAttributes.Directory) == 0) bytes += entry.Bytes;
                    else if ((entry.Attributes & FileAttributes.ReparsePoint) == 0 || !IsLink(entry.Path)) pending.Push(entry.Path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { unreadable++; }
            if (++read % 256 == 0) progress?.Invoke(read);
            return bytes;
        }

        here = Read(root);
        var sizes = new List<FolderSize>();
        foreach (string folder in pending.ToArray())
        {
            pending.Clear();
            pending.Push(folder);
            long bytes = 0;
            while (pending.TryPop(out string? next)) bytes += Read(next);
            sizes.Add(new(folder, Path.GetFileName(folder), bytes));
        }
        progress?.Invoke(read);
        return new(root, [.. sizes.OrderByDescending(size => size.Bytes).ThenBy(size => size.Name, StringComparer.OrdinalIgnoreCase).Take(Shown)], here + sizes.Sum(size => size.Bytes), unreadable);
    }

    // A junction or a symbolic link leads elsewhere, perhaps back up; OneDrive's folders are reparse points too, and lead nowhere.
    private static bool IsLink(string folder)
    {
        try { return new DirectoryInfo(folder).LinkTarget is not null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }
}
