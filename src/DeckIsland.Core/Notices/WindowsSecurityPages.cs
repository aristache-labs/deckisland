namespace DeckIsland.Core.Notices;

// The page of Windows Security a notice of Windows' own protection is about. Its toasts name no page an outside program can
// replay, so opening one only led to an application that could not be started. Pure: opening is the Windows side's job.
public static class WindowsSecurityPages
{
    public const string Scheme = "windowsdefender:", Home = "windowsdefender://";

    // Exact senders only: "Windows.SystemToast." alone is also Bluetooth's, printing's and others'.
    private static readonly HashSet<string> Senders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows.Defender", "Microsoft.Windows.Defender", "Windows.Defender.SecurityCenter", "Windows.Defender.MpUxDlp",
        "Windows.SystemToast.SecurityCenter", Maintenance, "Microsoft.SecHealthUI_8wekyb3d8bbwe!SecHealthUI"
    };
    // Also tells of backups and maintenance, which Windows Security has no page for: only a word it knows opens a page.
    private const string Maintenance = "Windows.SystemToast.SecurityAndMaintenance";

    // The pages as Windows Security names them, with the words that tell of each (English, Chinese, Romanian). The first that
    // matches wins; threats come last, as "Microsoft Defender Antivirus" heads notices about the others too.
    private static readonly (string Page, string[] Words)[] Pages =
    [
        ("network", ["firewall", "network protection", "防火墙", "paravan"]),
        ("appbrowser", ["appbrowser", "smartscreen", "app & browser", "app and browser", "应用和浏览器"]),
        ("devicesecurity", ["devicesecurity", "coreisolation", "core isolation", "memory integrity", "secure boot", "security processor", "device security",
            "内核隔离", "内存完整性", "设备安全性", "integritatea memoriei", "securitatea dispozitivului"]),
        ("account", ["accountprotection", "account protection", "windows hello", "dynamic lock", "帐户保护", "账户保护", "protecția contului"]),
        ("perfhealth", ["perfhealth", "device performance", "设备性能", "performanța dispozitivului"]),
        ("family", ["family options", "家庭选项", "opțiuni pentru familie"]),
        ("threat", ["threat", "virus", "malware", "ransomware", "scan", "real-time protection", "威胁", "病毒", "恶意软件", "扫描", "实时保护", "amenințăr", "protecția în timp real"])
    ];

    // Null: not a notice of Windows Security, or nothing known to open for it.
    public static string? For(string appId, string? launch, string text)
    {
        if (!Senders.Contains(appId)) return null;
        launch = launch?.Trim() ?? "";
        if (launch.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase) && !launch.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '"')) return launch;
        string? page = Page(launch) ?? Page(text);
        if (page is null && appId.Equals(Maintenance, StringComparison.OrdinalIgnoreCase)) return null;
        return Home + page;
    }

    private static string? Page(string text)
        => Pages.FirstOrDefault(page => page.Words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase))).Page;
}
