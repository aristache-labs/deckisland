// Ported from BrimDeck (MoFeng2223/BrimDeck), renamed for DeckIsland.
using DeckIsland.Core;
using DeckIsland.Modules;

namespace DeckIsland;

// Module pages on the panel: DeckIsland keeps its fixed pages (DeckPage) and gathers every module page under one more,
// DeckPage.Modules, whose button lists them (MainWindow.Modules.cs). BrimDeck's string page directory has no twin here.
public partial class App
{
    // The running modules' pages in their declared order, then by id so the same set always lists the same way.
    internal IReadOnlyList<Contribution<ModulePage>> ModulePages() => Modules is null ? [] : [.. Modules.Registry.List<ModulePage>()
        .OrderBy(e => e.Value.Order).ThenBy(e => e.Id, StringComparer.Ordinal)];
    private void InitializeModulePages() => DeckPages.ModulePagesPresent = () => !ModulesSkippedForSession && ModulePages().Count > 0;
}
