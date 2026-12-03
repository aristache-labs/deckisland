using System.IO;
using DeckIsland;
using DeckIsland.Core;
using DeckIsland.Modules;

internal static partial class Program
{
    // A package built outside the repository against the exported SDK (scripts/ExportModuleSdk.ps1). Its folder is passed in
    // DECKISLAND_SDK_MODULE; without it the group checks nothing. The host catalog must discover and run it like any module.
    private static async Task SdkPackageChecks()
    {
        if (Environment.GetEnvironmentVariable("DECKISLAND_SDK_MODULE") is not { Length: > 0 } package || !Directory.Exists(package))
        { Console.WriteLine("sdk-package: DECKISLAND_SDK_MODULE not set; skipped."); return; }
        string mods = Path.Combine(_root, "sdk-mods"), target = Path.Combine(mods, Path.GetFileName(Path.TrimEndingDirectorySeparator(package)));
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(package)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        var catalog = new ModuleCatalog(mods, Path.Combine(_root, "sdk-shadow"), [typeof(ModuleUi).Assembly, typeof(DeckSettings).Assembly]);
        var found = catalog.Discover();
        Check("SDK-built package is discovered", found.Count == 1 && catalog.Failures.Count == 0);
        if (found.Count != 1) return;
        using var host = Host();
        await host.ReconcileAsync([catalog.Definition(found[0], true)]);
        Check("SDK-built package starts", host.Modules.Single().Status == ModuleStatus.Ready);
        Check("SDK-built package registers its page", host.Registry.List<ModulePage>().Any(page => page.ModuleId == found[0].Manifest.Id));
        await host.ReconcileAsync([]);
        Check("SDK-built package stops cleanly", host.Registry.List<ModulePage>().Count == 0);
    }
}
