using System.Runtime.InteropServices;
using Windows.Media.Audio;

namespace DeckIsland.Native;

// Windows' spatial sound for an output, as Settings → Sound sets it.
internal static class SpatialSound
{
    public sealed record Format(string Id, string Name);
    public sealed record State(string Output, IReadOnlyList<Format> Formats, string Active);

    public const string Off = "{00000000-0000-0000-0000-000000000000}";

    // The endpoint's id as WinRT names it: the interface class of audio outputs round Core Audio's.
    private static SpatialAudioDeviceConfiguration Of(string output) =>
        SpatialAudioDeviceConfiguration.GetForDeviceId($@"\\?\SWD#MMDEVAPI#{output}#{{e6327cad-dcec-4949-ae8a-991e976a79d2}}");

    /// <summary>What the output can use and uses now; null when it has no spatial sound. Slow (it asks which apps are installed).</summary>
    public static State? Read(string output)
    {
        try
        {
            var device = Of(output);
            if (!device.IsSpatialAudioSupported) return null;
            // Windows calls a format supported whether or not the app that makes it is there: those without theirs are left out.
            var apps = new Windows.Management.Deployment.PackageManager().FindPackagesForUser("").Select(package => package.Id.Name).ToList();
            bool dolby = apps.Any(name => name.StartsWith("DolbyLaboratories.DolbyAccess", StringComparison.OrdinalIgnoreCase));
            bool dts = apps.Any(name => name.StartsWith("DTSInc.", StringComparison.OrdinalIgnoreCase));
            string active = device.DefaultSpatialAudioFormat is { Length: > 0 } format ? format : Off;
            (string Id, string Name, bool Installed)[] known =
            [
                (SpatialAudioFormatSubtype.DolbyAtmosForSpeakers, "Dolby Atmos for Speakers", dolby),
                (SpatialAudioFormatSubtype.DolbyAtmosForHomeTheater, "Dolby Atmos for home theater", dolby),
                (SpatialAudioFormatSubtype.WindowsSonic, "Windows Sonic for Headphones", true),
                (SpatialAudioFormatSubtype.DolbyAtmosForHeadphones, "Dolby Atmos for Headphones", dolby),
                (SpatialAudioFormatSubtype.DTSHeadphoneX, "DTS Headphone:X", dts),
                (SpatialAudioFormatSubtype.DTSXUltra, "DTS:X Ultra", dts),
            ];
            return new State(output, [.. known.Where(f => Same(f.Id, active) || (f.Installed && device.IsSpatialAudioFormatSupported(f.Id))).Select(f => new Format(f.Id, f.Name))], active);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { return null; }
    }

    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static async Task<bool> Set(string output, string format)
    {
        try { return (await Of(output).SetDefaultSpatialAudioFormatAsync(format)).Status == SetDefaultSpatialAudioFormatStatus.Succeeded; }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { return false; }
    }
}
