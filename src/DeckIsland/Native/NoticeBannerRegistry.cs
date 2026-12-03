using System.IO;
using DeckIsland.Core.Notices;
using Microsoft.Win32;

namespace DeckIsland.Native;

// Windows' per-application banner switch (NoticeBanners): HKCU only, the ShowBanner value only. Enabled is read, never written.
// Nothing is restarted, neither the application nor Explorer.
internal sealed class NoticeBannerRegistry : IBannerRegistry
{
    private const string ShowBanner = "ShowBanner", Enabled = "Enabled";

    private static string Path(string appId) => NoticeBanners.Usable(appId) ? NoticeBanners.SettingsKey + "\\" + appId : throw new ArgumentException("Unusable application id.", nameof(appId));

    public BannerReading Read(string appId)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Path(appId));
            if (key is null) return new(false, null, null);
            return new(true, Dword(key, ShowBanner), Dword(key, Enabled), Other(key));
        }
        catch (ArgumentException) { throw new IOException("Unusable application id."); }
    }

    // Only a DWORD is Windows' switch; a value of another kind (a string someone wrote) is not, and is kept as it is (Other).
    private static int? Dword(RegistryKey key, string name) => key.GetValue(name) is int value && key.GetValueKind(name) == RegistryValueKind.DWord ? value : null;

    private static BannerValue? Other(RegistryKey key)
    {
        if (key.GetValue(ShowBanner, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not { } value) return null;
        var kind = key.GetValueKind(ShowBanner);
        return kind switch
        {
            RegistryValueKind.DWord => null,
            RegistryValueKind.String or RegistryValueKind.ExpandString => new(kind.ToString(), (string)value),
            RegistryValueKind.MultiString => new(kind.ToString(), string.Join('\n', (string[])value)),
            RegistryValueKind.QWord => new(kind.ToString(), ((long)value).ToString(System.Globalization.CultureInfo.InvariantCulture)),
            RegistryValueKind.Binary => new(kind.ToString(), Convert.ToBase64String((byte[])value)),
            _ => new(RegistryValueKind.Binary.ToString(), Convert.ToBase64String(value as byte[] ?? []))
        };
    }

    public void WriteValue(string appId, BannerValue value)
    {
        try
        {
            if (!Enum.TryParse<RegistryValueKind>(value.Kind, out var kind)) throw new IOException("Unknown value kind.");
            object data = kind switch
            {
                RegistryValueKind.String or RegistryValueKind.ExpandString => value.Data,
                RegistryValueKind.MultiString => value.Data.Split('\n'),
                RegistryValueKind.QWord => long.Parse(value.Data, System.Globalization.CultureInfo.InvariantCulture),
                RegistryValueKind.Binary => Convert.FromBase64String(value.Data),
                _ => throw new IOException("Unknown value kind.")
            };
            using var key = Registry.CurrentUser.CreateSubKey(Path(appId), writable: true);
            key.SetValue(ShowBanner, data, kind);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException) { throw new IOException("The earlier value cannot be written back.", ex); }
    }

    public void Write(string appId, int? showBanner)
    {
        try
        {
            if (showBanner is { } value)
            {
                using var key = Registry.CurrentUser.CreateSubKey(Path(appId), writable: true);
                key.SetValue(ShowBanner, value, RegistryValueKind.DWord);
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(Path(appId), writable: true);
                key?.DeleteValue(ShowBanner, throwOnMissingValue: false);
            }
        }
        catch (ArgumentException) { throw new IOException("Unusable application id."); }
    }

    public void DeleteKeyIfEmpty(string appId)
    {
        try
        {
            string path = Path(appId);
            using (var key = Registry.CurrentUser.OpenSubKey(path))
                if (key is null || key.ValueCount > 0 || key.SubKeyCount > 0) return;
            Registry.CurrentUser.DeleteSubKey(path, throwOnMissingSubKey: false);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { }
    }

    public static string LedgerPath(string dataFolder) => System.IO.Path.Combine(dataFolder, BannerLedger.FileName);

    // Gives every banner DeckIsland turned off back to Windows (the uninstaller runs DeckIsland.exe --restore-banners). Returns
    // whether everything recorded was restored; when not, the ledger stays for another try, and the uninstaller keeps it.
    public static bool RestoreAll(string dataFolder)
    {
        string path = LedgerPath(dataFolder);
        if (BannerLedger.Load(path) is not { } ledger) return false;
        NoticeBanners.Reconcile(new HashSet<string>(), switchOn: false, ledger, new NoticeBannerRegistry(), () => ledger.Save(path));
        return ledger.Records.Count == 0;
    }
}
