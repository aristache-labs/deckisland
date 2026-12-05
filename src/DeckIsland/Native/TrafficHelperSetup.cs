using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using AgentSpeed.Core.Traffic.Windows;

namespace DeckIsland.Native;

// The traffic helper (agent-speed's WINDOWS-SERVICE): a small Windows service that counts network bytes per process through ETW, which
// a normal user cannot start. Its single file is embedded in a release build; installing or removing it is one elevated run of the file
// itself, started only by the user's click, with one UAC prompt. A build without the file (a development build) has no helper to install.
internal static class TrafficHelperSetup
{
    // The helper's published file, embedded by the release build (-p:TrafficHelperExe=<path>).
    internal const string ResourceName = "DeckIsland.TrafficHelper.exe";
    private const int MaxBytes = 64 * 1024 * 1024;

    internal sealed record Image(byte[] Bytes, string Sha256);

    private static readonly Lazy<Image?> Embedded = new(Read);

    internal static bool Available => Embedded.Value is not null;

    private static Image? Read()
    {
        try
        {
            using var stream = typeof(TrafficHelperSetup).Assembly.GetManifestResourceStream(ResourceName);
            if (stream is null || stream.Length is <= 0 or > MaxBytes) return null;
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return new Image(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { return null; }
    }

    // What the service control manager says about the helper: whether it exists, runs, and lets this user read it.
    internal static HelperServiceInfo State() => OperatingSystem.IsWindows() ? HelperServiceControl.Query() : HelperServiceInfo.NotInstalled;

    internal static Task<HelperInstallResult> InstallAsync(nint owner) => Embedded.Value is { } image
        ? HelperInstaller.InstallAsync(image.Bytes, image.Sha256, owner)
        : Task.FromResult(new HelperInstallResult(HelperInstallOutcome.Failed, 0, "This build does not include the traffic helper."));

    internal static Task<HelperInstallResult> RemoveAsync(nint owner) => Embedded.Value is { } image
        ? HelperInstaller.RemoveAsync(image.Bytes, image.Sha256, owner)
        : Task.FromResult(new HelperInstallResult(HelperInstallOutcome.Failed, 0, "This build does not include the traffic helper."));
}
