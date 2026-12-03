using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using DeckIsland;
using DeckIsland.Core;
using DeckIsland.Modules;

internal static partial class Program
{
    private sealed class SampleSignals(ModuleServiceScope scope, DateTimeOffset now) : IModuleMedia, IModuleSystem, IModuleHostState
    {
        ModuleMediaSnapshot IModuleSnapshotReader<ModuleMediaSnapshot>.GetSnapshot()
            => new(0, now, ModuleDataStatus.Unavailable, "", "", "", "", "", null, null);
        ModuleSystemSnapshot IModuleSnapshotReader<ModuleSystemSnapshot>.GetSnapshot()
            => new(0, now, ModuleDataStatus.Unavailable, null, null, null, null, null, null, null);
        ModuleHostStateSnapshot IModuleSnapshotReader<ModuleHostStateSnapshot>.GetSnapshot() => new(0, now);
        public IDisposable Subscribe(Action<ModuleMediaSnapshot> listener) => scope.Subscribe(new ModuleSnapshotSource<ModuleMediaSnapshot>(((IModuleMedia)this).GetSnapshot()), listener);
        public IDisposable Subscribe(Action<ModuleSystemSnapshot> listener) => scope.Subscribe(new ModuleSnapshotSource<ModuleSystemSnapshot>(((IModuleSystem)this).GetSnapshot()), listener);
        public IDisposable Subscribe(Action<ModuleHostStateSnapshot> listener) => scope.Subscribe(new ModuleSnapshotSource<ModuleHostStateSnapshot>(((IModuleHostState)this).GetSnapshot()), listener);
    }

    private sealed class SampleControls : IModuleHostControl, IModuleAccentControl
    {
        public IModulePageControl Pages => throw new InvalidOperationException("The fixture does not open a window.");
        public IModulePanelControl Panel => throw new InvalidOperationException("The fixture does not open a window.");
        public IModuleMediaControl Media => throw new InvalidOperationException("The fixture does not control media.");
        public IModuleAccentControl Accent => this;
        public ModuleAccentResult RequestAccentOverride(string color) => new(ModuleHostResultKind.Rejected);
    }

    private static void SamplePackageChecks()
    {
        _ = Application.Current ?? new Application();
        string installed = Path.Combine(_root, "separate-samples"), data = Path.Combine(_root, "sample-data");
        foreach (string package in _artifacts.Samples)
        {
            string target = Path.Combine(installed, new DirectoryInfo(package).Name);
            Directory.CreateDirectory(target);
            foreach (string file in Directory.EnumerateFiles(package)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }
        var catalog = new ModuleCatalog(installed, Path.Combine(_root, "sample-cache"), [typeof(ModuleUi).Assembly, typeof(DeckSettings).Assembly]);
        var packages = catalog.Discover();
        Check("four separately installed sample packages are discovered by SDK 1.11",
            ModuleApi.Minor == 11 && catalog.Failures.Count == 0 && packages.Select(p => p.Manifest.Id).Order()
                .SequenceEqual(new[] { "calendar", "sample-notes", "sample-reading-progress", "sample-usage-alerts" }));
        Check("sample packages carry their DLLs and no shared SDK or desktop assemblies",
            packages.All(p => p.Manifest.Assembly is { } assembly && File.Exists(Path.Combine(p.Directory, assembly)) && !Directory.EnumerateFiles(p.Directory, "*.dll")
                .Select(Path.GetFileName).Any(name => name is "DeckIsland.dll" or "DeckIsland.Core.dll" or "DeckIsland.UI.dll" or "DeckIsland.Modules.Abstractions.dll")));
        var scheduler = new Scheduler();
        var now = DateTimeOffset.UtcNow;
        var source = new ModuleSnapshotSource<ModuleUsageSnapshot>(new(0, now, []));
        int notices = 0;
        ModuleHost? configured = null;
        using var host = configured = new ModuleHost(data, scheduler, [], App.ModuleKinds(),
        [
            ModuleService.Of<IModulePresentation>(ModuleApi.UiPresentation, scope => new TestPresentation(scope)),
            ModuleService.Of<IModuleHostState>(ModuleApi.HostState, scope => new SampleSignals(scope, now)),
            ModuleService.Of<IModuleCommands>(ModuleApi.CommandsInvoke, scope => new ScopedCommands(() => configured!, scope)),
            ModuleService.Of<IModuleHostControl>(ModuleApi.HostControl, _ => new SampleControls()),
            ModuleService.Of<IModuleUsage>(ModuleApi.UsageRead, scope => new UsageClient(scope, source)),
            ModuleService.Of<IModuleMedia>(ModuleApi.MediaRead, scope => new SampleSignals(scope, now)),
            ModuleService.Of<IModuleSystem>(ModuleApi.SystemRead, scope => new SampleSignals(scope, now)),
            ModuleService.Of<IModuleNotifications>(ModuleApi.NotificationsShow, scope => new AuthoringNotices(scope, _ => notices++, () => ModuleNoticeResult.Queued))
        ]);
        host.ReconcileAsync(packages.Select(p => catalog.Definition(p, true))).GetAwaiter().GetResult();
        Check("all four external sample modules activate: " + string.Join(", ", host.Modules.Select(m => $"{m.Id}={m.Status}")) + "; " + string.Join("; ", host.Faults.Select(f => f.Message)),
            host.Modules.Count == 4 && host.Modules.All(m => m.Status == ModuleStatus.Ready && !m.BuiltIn));
        if (host.Modules.Count != 4 || host.Modules.Any(m => m.Status != ModuleStatus.Ready)) return;
        var owner = new Grid();
        ModuleViewContext ViewContext() => new(owner, _ => { }, _ => { }, _ => { });
        var pages = host.Registry.List<ModulePage>();
        Check("all four packages register a page", pages.Select(p => p.ModuleId).Distinct().Count() == 4);
        var previousContext = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            foreach (var page in pages)
            {
                using var view = new ModuleViewHost(host, page.ModuleId, ViewContext(), page.Value.CreateView, page.Value.CreateViewAsync);
                for (int attempt = 0; view.IsLoading && attempt < 20; attempt++) Pump();
                view.SetViewport(580, 310);
                view.Measure(new(580, 310));
                view.Arrange(new(0, 0, 580, 310));
                Check(page.ModuleId + " mounts a bounded view", view.View is not null && view.DesiredSize.Width <= 580.01 && view.DesiredSize.Height <= 310.01);
            }
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
        var compact = host.Registry.List<IModuleCompactPart>().Single(e => e.ModuleId == "sample-reading-progress");
        using (var view = new ModuleViewHost(host, compact.ModuleId, ViewContext(), compact.Value.CreateView))
        {
            Check("reading progress declares a compact width", view.CompactDimensions()?.Width is > 0);
            var command = host.Registry.List<IModuleCommand>().Single(e => e.Id == "sample-reading-progress:next-page");
            var result = command.Value.ExecuteAsync(null, CancellationToken.None).GetAwaiter().GetResult();
            var saved = new ModuleStorage(Path.Combine(data, compact.ModuleId)).Read<JsonElement>("reading");
            Check("reading progress command persists the new page", result.Kind == ModuleCommandResultKind.Completed && saved.GetProperty("Page").GetInt32() == 1);
        }
        source.Publish(new(1, now, [new("codex", "Codex", ModuleDataStatus.Available, now,
            [new("five-hour", "percent", "Five hour", 90, null, null, null, "%", "", false, now.AddHours(1), 300)], false, 0, 0, 0)]));
        scheduler.Tick();
        Check("usage sample shows one threshold notice and deduplicates it", notices == 1);
        var calendar = host.Registry.List<IModuleSettings>().Single(e => e.ModuleId == "calendar").Value;
        Check("calendar exposes lunar dates and local reminders without external sources or holiday rules",
            calendar.Fields.Any(f => f.Key == "lunar") && calendar.Fields.Any(f => f.Key == "reminder")
            && calendar.Fields.All(f => f.Key is not ("vivo" or "holiday")));
        Check("sample modules report no host faults: " + string.Join("; ", host.Faults.Select(f => f.Message)), host.Faults.Count == 0);
        host.ReconcileAsync([]).GetAwaiter().GetResult();
        Check("sample packages release their timers and subscriptions", scheduler.Callbacks.Count == 0 && source.SubscriberCount == 0);
    }
}
