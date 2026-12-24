using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DeckIsland.Core;

/// <summary>Why a backup cannot be restored.</summary>
public enum BackupProblem { Unreadable, NotABackup, Newer, Damaged }
public sealed class BackupException(BackupProblem problem, Exception? inner = null) : Exception(problem.ToString(), inner) { public BackupProblem Problem { get; } = problem; }

// The user's settings, planner and own files in one zip. What goes in is a list of names, not everything but some: a file added to the data
// folder later stays out until it is listed here. Sign-ins, keys, the vault, the clipboard and histories are never in it.
// Restoring checks the whole zip and lays its files ready (Stage); they take their places at the next start, before anything is read
// (Apply), and a failure there puts the old ones back.
public static class SettingsBackup
{
    public const int Format = 1;
    private const string ManifestName = "manifest.json", Pending = "restore-pending", Previous = "before-restore", Ready = "ready", Saved = "saved", SettingsFile = "settings.json";
    private const long MaxFile = 64L * 1024 * 1024, MaxTotal = 512L * 1024 * 1024;
    private const int MaxFiles = 5000;
    private static readonly string[] Single = [SettingsFile, "agenda.json", "dock-replacement.json", "wallpapers/wallpaper.json"];
    private static readonly (string Folder, string[]? Types)[] Folders =
    [
        ("themes", [".json"]), ("sounds", [".wav", ".mp3", ".m4a", ".aac", ".wma", ".ogg", ".flac"]),
        ("wallpapers", [".jpg", ".jpeg", ".png", ".bmp", ".webp", ".gif"]), ("modules-data", [".json", ".txt"])
    ];
    // Settings that stay with this PC: the key of the phone's link, what older versions saved, and the record of apps used.
    private static readonly string[] Kept = ["PhoneSyncToken", "Snapshots", "ScreenTimeDetails", "ScreenTimeHistory", "ScreenTimePaths"];

    private sealed record Manifest(string App, int Format, string Version, DateTime Created, List<Item> Files);
    private sealed record Item(string Path, long Size, string Hash);

    /// <summary>Whether a backup may hold a file of this name, written with slashes.</summary>
    public static bool Allowed(string path)
    {
        if (path.Length is 0 or > 200 || path.Any(c => c < ' ' || "\\:*?\"<>|".Contains(c))) return false;
        var parts = path.Split('/');
        if (parts.Any(part => part.Length == 0 || part != part.Trim() || part.EndsWith('.') || Device(part))) return false;
        if (Single.Contains(path)) return true;
        return parts.Length > 1 && Folders.Any(folder => folder.Folder == parts[0] && folder.Types!.Contains(Path.GetExtension(path).ToLowerInvariant()));
    }

    // CON, COM1 and the like name devices, whatever follows the dot.
    private static bool Device(string part) => part.Split('.')[0].TrimEnd().ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
        or ['C', 'O', 'M', >= '0' and <= '9'] or ['L', 'P', 'T', >= '0' and <= '9'];

    /// <summary>Writes a backup of a data folder. The settings are taken from the file, so they are saved first.</summary>
    public static void Create(string data, string zip, string version)
    {
        string partial = zip + ".partial";
        try
        {
            using (var archive = new ZipArchive(File.Create(partial), ZipArchiveMode.Create))
            {
                var items = new List<Item>();
                foreach (string path in Present(data))
                {
                    byte[] bytes = path == SettingsFile ? Shareable(File.ReadAllBytes(Full(data, path)), version) : File.ReadAllBytes(Full(data, path));
                    using (var entry = archive.CreateEntry(path).Open()) entry.Write(bytes);
                    items.Add(new(path, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes))));
                }
                using var manifest = archive.CreateEntry(ManifestName).Open();
                JsonSerializer.Serialize(manifest, new Manifest("DeckIsland", Format, version, DateTime.UtcNow, items));
            }
            File.Move(partial, zip, overwrite: true);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    private static string Full(string root, string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

    // The data folder's files that belong in a backup, links left out and nothing larger than restoring takes.
    private static List<string> Present(string data)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var found = Single.Where(path => File.Exists(Full(data, path)));
        foreach (var (folder, _) in Folders)
            if (Directory.Exists(Path.Combine(data, folder)))
                found = found.Concat(Directory.EnumerateFiles(Path.Combine(data, folder), "*", options).Select(file => Path.GetRelativePath(data, file).Replace(Path.DirectorySeparatorChar, '/')));
        return [.. found.Distinct(StringComparer.OrdinalIgnoreCase).Where(path => Allowed(path) && new FileInfo(Full(data, path)).Length <= MaxFile).Take(MaxFiles)];
    }

    private static byte[] Shareable(byte[] settings, string version)
    {
        var root = Parse(settings);
        // A file a newer version wrote holds this version's settings among its snapshots.
        if (root["AppVersion"]?.ToString() is { } wrote && ApplicationVersion.Parse(wrote) > ApplicationVersion.Parse(version) && root["Snapshots"] is JsonObject snapshots
            && snapshots.FirstOrDefault(pair => ApplicationVersion.Parse(pair.Key) == ApplicationVersion.Parse(version)).Value is JsonObject own) root = (JsonObject)own.DeepClone();
        Strip(root);
        return JsonSerializer.SerializeToUtf8Bytes(root);
    }

    // At any depth: a profile holds settings of its own.
    private static void Strip(JsonNode? node)
    {
        if (node is JsonObject thing) { foreach (string name in Kept) thing.Remove(name); foreach (var (_, child) in thing) Strip(child); }
        else if (node is JsonArray list) foreach (var child in list) Strip(child);
    }

    private static JsonObject Parse(byte[] json) => JsonNode.Parse(json.AsSpan().StartsWith("\uFEFF"u8) ? json.AsSpan(3) : json) as JsonObject ?? throw new JsonException();

    /// <summary>Checks a backup and lays its files ready for the next start. Throws BackupException, leaving nothing behind.</summary>
    public static void Stage(string zip, string data, Version running)
    {
        string pending = Path.Combine(data, Pending);
        try
        {
            Discard(pending);
            using var archive = ZipFile.OpenRead(zip);
            var manifest = ReadManifest(archive);
            if (manifest.Format > Format || !Version.TryParse(manifest.Version, out var made) || made > running) throw new BackupException(BackupProblem.Newer);
            var names = manifest.Files.Select(item => item.Path).ToList();
            if (names.Count > MaxFiles || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count || !names.Contains(SettingsFile) || !names.All(Allowed)
                || !archive.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal).SequenceEqual(names.Append(ManifestName).Order(StringComparer.Ordinal))) throw new BackupException(BackupProblem.Damaged);
            long total = 0;
            foreach (var item in manifest.Files)
            {
                byte[] bytes = Read(archive.GetEntry(item.Path)!, Math.Min(MaxFile, MaxTotal - total));
                total += bytes.Length;
                if (bytes.Length != item.Size || Convert.ToHexString(SHA256.HashData(bytes)) != item.Hash) throw new BackupException(BackupProblem.Damaged);
                if (Single.Contains(item.Path)) bytes = JsonSerializer.SerializeToUtf8Bytes(item.Path == SettingsFile ? Clean(bytes) : Parse(bytes));
                string target = Full(pending, item.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, bytes);
            }
            // Last: without it the next start takes nothing from here.
            File.WriteAllText(Path.Combine(pending, Ready), "");
        }
        catch (BackupException) { Drop(pending); throw; }
        catch (InvalidDataException ex) { Drop(pending); throw new BackupException(BackupProblem.NotABackup, ex); }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { Drop(pending); throw new BackupException(BackupProblem.Damaged, ex); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { Drop(pending); throw new BackupException(BackupProblem.Unreadable, ex); }

        static JsonObject Clean(byte[] settings) { var root = Parse(settings); Strip(root); return root; }
    }

    private static Manifest ReadManifest(ZipArchive archive)
    {
        if (archive.GetEntry(ManifestName) is not { } entry) throw new BackupException(BackupProblem.NotABackup);
        try
        {
            return JsonSerializer.Deserialize<Manifest>(Read(entry, 4 * 1024 * 1024)) is { App: "DeckIsland", Version: not null, Files: { } files } manifest && files.All(item => item is { Path: not null, Hash: not null })
                ? manifest : throw new BackupException(BackupProblem.NotABackup);
        }
        catch (JsonException ex) { throw new BackupException(BackupProblem.NotABackup, ex); }
    }

    // By what comes out, not by the size the zip claims.
    private static byte[] Read(ZipArchiveEntry entry, long limit)
    {
        using var stream = entry.Open();
        using var bytes = new MemoryStream();
        var buffer = new byte[81920];
        for (int read; (read = stream.Read(buffer)) > 0;)
        {
            if (bytes.Length + read > limit) throw new BackupException(BackupProblem.Damaged);
            bytes.Write(buffer, 0, read);
        }
        return bytes.ToArray();
    }

    private static void Discard(string folder) { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

    private static void Drop(string folder) { try { Discard(folder); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    /// <summary>At the start, before anything is read: puts a restore laid ready in place. Null when there was none, else whether it worked.
    /// The files it replaces stay in "before-restore"; nothing the backup does not have is removed.</summary>
    public static bool? Apply(string data)
    {
        string pending = Path.Combine(data, Pending), previous = Path.Combine(data, Previous);
        if (!File.Exists(Path.Combine(pending, Ready))) { Drop(pending); return null; }
        var files = Directory.EnumerateFiles(pending, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(pending, file).Replace(Path.DirectorySeparatorChar, '/')).Where(Allowed).ToList();
        bool saved = File.Exists(Path.Combine(pending, Saved));
        try
        {
            // A start cut short after this point goes on from here, so the first copies stay the true ones.
            if (!saved)
            {
                Discard(previous);
                Directory.CreateDirectory(previous);
                foreach (string path in files.Where(path => File.Exists(Full(data, path)))) Copy(Full(data, path), Full(previous, path));
                File.WriteAllText(Path.Combine(pending, Saved), "");
                saved = true;
            }
            foreach (string path in files)
                if (path == SettingsFile) Write(Full(data, path), WithKept(Full(pending, path), Full(previous, path)));
                else Copy(Full(pending, path), Full(data, path));
            Discard(pending);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            // Never tried again: by the next start the user will have changed things, and those would be lost.
            Quietly(() => File.Delete(Path.Combine(pending, Ready)));
            // Each on its own, so one that is held or read-only does not keep the others from going back.
            if (saved)
                foreach (string path in files)
                    Quietly(() =>
                    {
                        if (File.Exists(Full(previous, path))) Copy(Full(previous, path), Full(data, path));
                        else if (File.Exists(Full(data, path))) File.Delete(Full(data, path));
                    });
            Drop(pending);
            return false;
        }
    }

    // The restored settings with what stays on this PC. Settings that cannot be read have nothing to keep.
    private static byte[] WithKept(string restored, string current)
    {
        var root = Parse(File.ReadAllBytes(restored));
        JsonObject? old = null;
        if (File.Exists(current))
        {
            try
            {
                old = Parse(File.ReadAllBytes(current));
                foreach (string name in Kept) if (old[name] is { } value) root[name] = value.DeepClone();
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { old = null; }
        }
        root = Unlinked(root, old);
        return JsonSerializer.SerializeToUtf8Bytes(root);
    }

    // What may differ in a row, a mailbox or a calendar without changing where its key or password goes.
    private static readonly HashSet<string> Harmless = ["DisplayName", "Name", "Color", "Enabled", "ThemeColor", "WarningColor", "CriticalColor", "BalanceTarget", "QuotaOnline", "UsageSource", "SecretRevision", "Secret"];

    // The objects whose id names a secret on this PC (App.Secrets): usage rows, mailboxes and calendars, in the settings and in every profile.
    private static IEnumerable<(JsonObject Holder, string Property, string Kind, Guid Id)> SecretHolders(JsonNode? node, string list = "")
    {
        if (node is JsonArray items) { foreach (var item in items) foreach (var found in SecretHolders(item, list)) yield return found; }
        else if (node is JsonObject thing)
        {
            string property = thing.ContainsKey("InstanceId") ? "InstanceId" : list is "MailAccounts" or "CalendarSources" ? "Id" : "";
            if (property.Length > 0 && thing[property] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue(out string? text) && Guid.TryParse(text, out var id)) yield return (thing, property, property == "Id" ? list : "Row", id);
            foreach (var (name, child) in thing) foreach (var found in SecretHolders(child, name)) yield return found;
        }
    }

    // Keys and passwords stay on this PC under their owner's id, so a backup could name such an id beside another server or script. One
    // that is not as it is here now gets a new id: it comes back without its key, which is then entered again.
    private static JsonObject Unlinked(JsonObject restored, JsonObject? current)
    {
        var here = SecretHolders(current).ToLookup(holder => (holder.Kind, holder.Id), holder => holder.Holder);
        static bool Same(JsonObject a, JsonObject b) => a.Select(pair => pair.Key).Union(b.Select(pair => pair.Key)).Where(name => !Harmless.Contains(name)).All(name => JsonNode.DeepEquals(a[name], b[name]));
        var renamed = new Dictionary<Guid, Guid>();
        foreach (var (holder, _, kind, id) in SecretHolders(restored))
            if (!here[(kind, id)].Any(own => Same(holder, own))) renamed.TryAdd(id, Guid.NewGuid());
        if (renamed.Count == 0) return restored;
        foreach (var (holder, property, _, id) in SecretHolders(restored).ToList()) if (renamed.TryGetValue(id, out var fresh)) holder[property] = fresh.ToString();
        // What else in the settings refers to them, in either way an id is written.
        string json = restored.ToJsonString();
        foreach (var (old, fresh) in renamed)
            foreach (string form in new[] { "D", "N" }) json = Regex.Replace(json, old.ToString(form), fresh.ToString(form), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return Parse(System.Text.Encoding.UTF8.GetBytes(json));
    }

    private static void Quietly(Action step) { try { step(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    private static void Copy(string from, string to) => Write(to, File.ReadAllBytes(from));

    // Whole or not at all.
    private static void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string partial = path + ".restoring";
        File.WriteAllBytes(partial, bytes);
        File.Move(partial, path, overwrite: true);
    }
}
