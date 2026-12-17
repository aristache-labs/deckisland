// Modules on the panel: ported from BrimDeck (MoFeng2223/BrimDeck) and fitted to DeckIsland's fixed pages. BrimDeck gives every
// module page a page of its own (string page ids) and shows activities in a transient control bar; DeckIsland has neither, so:
// - every module page lives under one more page, DeckPage.Modules, whose switch button opens the chosen one (a menu picks among
//   several), and the page last shown is kept (DeckSettings.LastModulePage);
// - an active, non-passive activity takes the collapsed row the way a readout does (MainWindow.Hud.cs), and opening the panel
//   then shows the Modules page with the activity's expanded view above the module page.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DeckIsland.Core;
using DeckIsland.Modules;

namespace DeckIsland;

public partial class MainWindow
{
    // What modules read as the generic page id of the Modules page (App.HostState.cs); a module's own page is its contribution id.
    internal const string ModulesPageId = "@builtin/modules";
    private const double ActivityHeight = 76;
    private ModuleViewHost? _modulePage, _moduleExpandedView, _moduleCompactView;
    private Contribution<ModulePage>? _modulePageEntry;
    private Contribution<IModuleActivity>? _moduleActivity;
    private readonly List<(IModuleActivity Activity, string Owner, Action Handler)> _moduleWatches = [];
    private string? _preferredModuleActivityId;
    private bool _moduleOpening;

    internal string CurrentPageId => CurrentPage == DeckPage.Modules ? SelectedModulePage()?.Id ?? ModulesPageId : "@builtin/" + CurrentPage.ToString().ToLowerInvariant();
    internal ScreenContext CurrentScreenContext => _context;
    internal double DeviceScale => _pixelsPerDip;

    private ActivityState ActivityState => _moduleActivity is { } item
        ? _app.Modules.Invoke(item.ModuleId, "activity state", () => NormalizeActivity(item.Value.State)) ?? new(false, 0, false, UI.Accent)
        : new(false, 0, false, UI.Accent);
    private static ActivityState NormalizeActivity(ActivityState state)
    { _ = UI.Brush(state.Accent); return state with { Progress = double.IsFinite(state.Progress) ? Math.Clamp(state.Progress, 0, 1) : 0 }; }
    // The expanded strip repeats the page of a module that shows its own activity controls.
    private bool ExpandedStripShown => ModuleActivityPresented && _moduleActivity is { } activity
        && !(SelectedModulePage() is { } selected && selected.ModuleId == activity.ModuleId && selected.Value.ShowsActivityControls);
    internal bool ModuleActivityPresented => !_preview && Settings.Modules.Enabled && !_app.ModulesSkippedForSession && ActivityState.Active;
    // A passive activity offers only a reading (a compact part in BrimDeck's row, which DeckIsland does not place yet); a running
    // task takes the row.
    internal bool ModuleActivityTakesRow => ModuleActivityPresented && !ActivityState.Passive;
    internal ModuleViewContext ModuleContext => new(this, OpenModulePage, _app.OpenModuleSettings, ShowModuleActivity);

    private readonly Dictionary<string, (Contribution<IModuleCompactPart> Entry, ModuleViewHost View)> _compactContributions = [];

    private void ClearCompactContributions()
    {
        foreach (var item in _compactContributions.Values)
        {
            DetachModuleView(item.View);
            item.View.Dispose();
        }
        _compactContributions.Clear();
    }

    private IReadOnlyList<object> CompactContentOrder(CompactPart[]? minimal)
    {
        if (minimal is not null || EffectiveStyle == CompactStyle.Line || _app.Recording is not null)
        {
            ClearCompactContributions();
            return ((IReadOnlyList<CompactPart>?)minimal ?? Settings.CompactOrder(EffectiveStyle)).Cast<object>().ToArray();
        }
        var entries = _app.Modules?.Registry.List<IModuleCompactPart>()
            .Where(e => Settings.ShowsCompactContribution(EffectiveStyle, e.Id)).ToArray() ?? [];
        foreach (var (id, cached) in _compactContributions.ToArray())
            if (!entries.Any(entry => ReferenceEquals(entry, cached.Entry)))
            {
                DetachModuleView(cached.View);
                cached.View.Dispose();
                _compactContributions.Remove(id);
            }
        foreach (var entry in entries)
        {
            if (_compactContributions.ContainsKey(entry.Id)) continue;
            var view = new ModuleViewHost(_app.Modules!, entry.ModuleId, ModuleContext,
                context => entry.Value.CreateView(context),
                entry.Value is IModuleAsyncCompactPart asyncPart ? context => asyncPart.CreateViewAsync(context) : null);
            _compactContributions.Add(entry.Id, (entry, view));
            view.Mounted += () => Dispatcher.BeginInvoke(() => { if (IsLoaded && !_expanded) RenderCompact(); });
        }
        return Settings.CompactOrder(EffectiveStyle, entries.Select(e => e.Id));
    }

    private (ModuleViewHost View, double Width, double Height)? CompactContribution(string id, double scale, double maxWidth, double maxHeight)
    {
        if (!_compactContributions.TryGetValue(id, out var cached) || cached.View.CompactAbsent || cached.View.CompactDimensions() is not { } size) return null;
        static bool Valid(double? value) => value is > 0 && double.IsFinite(value.Value);
        if (!Valid(size.Width) && !Valid(size.Height))
        {
            _app.Modules.Diagnose(cached.Entry.ModuleId, id, "compact-size", "A compact contribution needs a positive finite width or height.");
            return null;
        }
        double width = (Valid(size.Compact) ? size.Compact!.Value : Valid(size.Width) ? size.Width!.Value : size.Height!.Value) * scale;
        double height = (Valid(size.Height) ? size.Height!.Value * scale : maxHeight);
        if (maxWidth < 1 || maxHeight < 1) return null;
        return (cached.View, Math.Clamp(width, 1, maxWidth), Math.Clamp(height, 1, maxHeight));
    }

    private void PlaceCompactContribution(ModuleViewHost view, double width, double height, double scale)
    {
        DetachModuleView(view);
        view.Margin = new Thickness(0);
        view.Width = width; view.Height = height;
        view.SetViewport(width, height, Math.Clamp(scale, .75, 2));
        view.SetPresented(!_expanded && IsVisible && !IsSuppressed && !_preview);
    }

    private void InitializeModuleViews()
    {
        IsVisibleChanged += (_, _) => RefreshModulePresentation();
        StateChanged += (_, _) => RefreshModulePresentation();
        RefreshModuleContributions();
        Closed += (_, _) => { ClearModuleWatches(); ReleaseModulePage(); ReleaseModuleActivityViews(); ClearCompactContributions(); };
    }

    // The running modules' pages and activities changed (App.QueueModuleViewsRefresh).
    internal void RefreshModuleContributions()
    {
        var entries = _app.Modules.Registry.List<IModuleActivity>();
        if (!entries.Select(e => e.Value).SequenceEqual(_moduleWatches.Select(w => w.Activity)))
        {
            ClearModuleWatches();
            foreach (var entry in entries)
            {
                Action handler = () => { if (Dispatcher.CheckAccess()) ModuleActivityChanged(); else if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(ModuleActivityChanged); };
                _app.Modules.Invoke(entry.ModuleId, "subscribe activity", () => { entry.Value.Changed += handler; return true; });
                _moduleWatches.Add((entry.Value, entry.ModuleId, handler));
            }
        }
        SelectModuleActivity();
        if (_modulePageEntry is not null && !_app.Modules.Registry.List<ModulePage>().Any(e => ReferenceEquals(e, _modulePageEntry))) ReleaseModulePage();
        // The Modules page comes and goes with the modules that offer one (DeckPages.ModulePagesPresent).
        if (IsLoaded) ApplySettings();
        ModuleActivityChanged();
    }
    private void ClearModuleWatches()
    {
        foreach (var (activity, owner, handler) in _moduleWatches)
            _app.Modules.Invoke(owner, "unsubscribe activity", () => { activity.Changed -= handler; return true; });
        _moduleWatches.Clear();
    }

    // A determined choice, not registration order: the user's own pick first, then a running task before a presence-only
    // reading, ties broken on the contribution id.
    private void SelectModuleActivity()
    {
        var entries = _app.Modules.Registry.List<IModuleActivity>();
        ActivityState? StateOf(Contribution<IModuleActivity> entry) => _app.Modules.Invoke(entry.ModuleId, "activity state", () => NormalizeActivity(entry.Value.State));
        var active = entries.Select(entry => (Entry: entry, State: StateOf(entry))).Where(item => item.State is { Active: true }).ToList();
        var selected = entries.FirstOrDefault(e => e.Id == _preferredModuleActivityId && active.Any(item => ReferenceEquals(item.Entry, e)))
            ?? active.OrderBy(item => item.State!.Passive ? 1 : 0).ThenBy(item => item.Entry.Id, StringComparer.Ordinal).Select(item => item.Entry).FirstOrDefault()
            ?? entries.OrderBy(e => e.Id, StringComparer.Ordinal).FirstOrDefault();
        if (ReferenceEquals(selected, _moduleActivity)) return;
        ReleaseModuleActivityViews(); _moduleActivity = selected;
    }
    private void ReleaseModuleActivityViews()
    {
        DetachModuleView(_moduleExpandedView); DetachModuleView(_moduleCompactView);
        _moduleExpandedView?.Dispose(); _moduleCompactView?.Dispose(); _moduleExpandedView = _moduleCompactView = null;
    }
    private static void DetachModuleView(FrameworkElement? element) { if (element?.Parent is Panel parent) parent.Children.Remove(element); }

    private bool _moduleKnownTakesRow;
    private void ModuleActivityChanged()
    {
        SelectModuleActivity();
        bool takes = ModuleActivityTakesRow;
        if (takes != _moduleKnownTakesRow)
        {
            _moduleKnownTakesRow = takes;
            if (!_expanded) RenderCompact();
        }
        else if (takes && !_expanded && _moduleCompactView?.View is null) RenderCompact();
        if (_expanded && CurrentPage == DeckPage.Modules) RenderModules();
        _moduleExpandedView?.Refresh(); _moduleCompactView?.Refresh(); _modulePage?.Refresh();
        RefreshModulePresentation();
    }

    // Which mounted views are on screen: a hidden view stops refreshing (ModuleViewContext.IsVisible).
    private void RefreshModulePresentation()
    {
        bool shown = IsVisible && WindowState != WindowState.Minimized && !IsSuppressed && !_preview && !_poweringOff;
        bool page = shown && _expanded && CurrentPage == DeckPage.Modules && ContentCanvas.Visibility == Visibility.Visible;
        _modulePage?.SetPresented(page);
        _moduleExpandedView?.SetPresented(page && ExpandedStripShown);
        foreach (var item in _compactContributions.Values)
            item.View.SetPresented(shown && !_expanded && item.View.IsVisible && !ModuleActivityTakesRow);
        _moduleCompactView?.SetPresented(shown && !_expanded && ModuleActivityTakesRow && _moduleCompactView.Parent is not null);
    }

    private void ShowModuleActivity(string id)
    {
        if (!_app.Modules.Registry.List<IModuleActivity>().Any(e => e.Id == id && _app.Modules.Invoke(e.ModuleId, "activity state", () => e.Value.State.Active))) return;
        if (!AllowModuleOpening(new ModuleActivityOpening(id))) return;
        _preferredModuleActivityId = id; SelectModuleActivity();
        OpenModulesPage(null);
    }
    private bool AllowModuleOpening<T>(T opening) where T : ModuleOpeningEvent
    {
        if (_moduleOpening) return false;
        _moduleOpening = true;
        try { _app.Modules.Publish(opening); return !opening.Cancelled; }
        finally { _moduleOpening = false; }
    }
    internal void OpenModulePageFromSettings(string id) => OpenModulePage(id);
    private void OpenModulePage(string id) => TryOpenModulePage(id);

    internal bool TryOpenModulePage(string id)
    {
        if (!DeckPages.Shown(Settings, DeckPage.Modules) || _app.ModulePages().FirstOrDefault(e => e.Id == id) is not { } requested) return false;
        if (!AllowModuleOpening(new ModulePageOpening(id)) || !DeckPages.Shown(Settings, DeckPage.Modules)
            || !_app.ModulePages().Any(e => ReferenceEquals(e, requested))) return false;
        OpenModulesPage(id);
        return CurrentPage == DeckPage.Modules;
    }

    // Shows the Modules page (on the given module page, when one is named) and opens the panel on it.
    private void OpenModulesPage(string? pageId)
    {
        if (!DeckPages.Shown(Settings, DeckPage.Modules)) return;
        if (pageId is not null) RememberModulePage(pageId);
        _hotkeyPage = DeckPage.Modules;
        try { if (_expanded) SelectPage(DeckPage.Modules); else SetExpanded(true); } finally { _hotkeyPage = null; }
        if (CurrentPage == DeckPage.Modules) RenderModules();
    }
    private void RememberModulePage(string id)
    {
        if (Settings.LastModulePage == id) return;
        Settings.LastModulePage = id; _app.PanelSettingsEdited(this);
    }

    // The page button: one module page opens at once; several open a menu to pick from.
    private void ModulesPage_Click(object sender, RoutedEventArgs e)
    {
        var pages = _app.ModulePages();
        if (pages.Count <= 1 || CurrentPage != DeckPage.Modules) { SelectPage(DeckPage.Modules); return; }
        var menu = new ContextMenu { PlacementTarget = ModulesPageButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var page in pages)
        {
            string id = page.Id;
            var item = new MenuItem { Header = Loc.T(page.Value.Title, page.Value.TitleEn), IsCheckable = true, IsChecked = SelectedModulePage()?.Id == id };
            item.Click += (_, _) => OpenModulePage(id);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
    private Contribution<ModulePage>? SelectedModulePage()
    {
        var pages = _app.ModulePages();
        return pages.FirstOrDefault(e => e.Id == Settings.LastModulePage) ?? pages.FirstOrDefault();
    }

    private void ReleaseModulePage()
    { DetachModuleView(_modulePage); _modulePage?.Dispose(); _modulePage = null; _modulePageEntry = null; }

    // The Modules page: the presented activity's expanded view on top (while one runs), the chosen module page below.
    private void RenderModules()
    {
        RefreshStatus();
        ShowPageContent(DeckPage.Modules);
        ModelToolbar.Visibility = ApplicationPages.Visibility = Visibility.Collapsed;
        if (!double.IsFinite(ContentCanvas.Height)) return;
        var header = PanelHeader.For(32, 18);
        if (Settings.UsagePage) header = header.WithControlsOf(CachedUsageHeader());
        ApplyHeader(header with { Row = Math.Max(header.Row, header.Height) });
        double bottom = ContentCanvas.Height < 180 ? 8 : 10, width = Math.Max(1, ContentCanvas.Width - 2 * header.Side);
        double height = Math.Max(1, ContentCanvas.Height - Math.Max(header.Row, header.Height) - bottom);
        ModulesContent.Margin = new Thickness(header.Side, 0, header.Side, bottom);
        ModulesContent.Children.Clear();
        var stack = new DockPanel { LastChildFill = true };
        if (ExpandedStripShown && _moduleActivity is { } activity)
        {
            if (_moduleExpandedView is null)
                _moduleExpandedView = new(_app.Modules, activity.ModuleId, ModuleContext, context => activity.Value.CreateView(context, ActivityViewKind.Expanded),
                    activity.Value is IModuleAsyncActivity asyncActivity ? context => asyncActivity.CreateViewAsync(context, ActivityViewKind.Expanded) : null);
            DetachModuleView(_moduleExpandedView);
            double activityHeight = Math.Min(ActivityHeight, height / 2);
            _moduleExpandedView.Height = activityHeight; _moduleExpandedView.Width = Math.Min(320, width);
            _moduleExpandedView.SetViewport(new ModuleViewport(Math.Min(320, width), activityHeight) { DeviceScale = _pixelsPerDip, ContentScale = _scale });
            DockPanel.SetDock(_moduleExpandedView, System.Windows.Controls.Dock.Top); stack.Children.Add(_moduleExpandedView);
            height -= activityHeight;
        }
        var selected = SelectedModulePage();
        if (!ReferenceEquals(selected, _modulePageEntry) || _modulePage is null)
        {
            ReleaseModulePage(); _modulePageEntry = selected;
            // One mount per page; language and theme updates keep it.
            if (selected is not null) _modulePage = new(_app.Modules, selected.ModuleId, ModuleContext, context => selected.Value.CreateView(context), selected.Value.CreateViewAsync);
        }
        if (_modulePage is not null)
        {
            DetachModuleView(_modulePage); stack.Children.Add(_modulePage);
            _modulePage.SetViewport(new ModuleViewport(width, Math.Max(1, height)) { DeviceScale = _pixelsPerDip, ContentScale = _scale });
        }
        else if (stack.Children.Count == 0) stack.Children.Add(UI.Centered(Loc.T("没有已启用的模组页面，请在设置的“模组”中启用。", "No module page is enabled. Turn one on under Modules in the settings."), 13, Look.Secondary));
        ModulesContent.Children.Add(stack);
        AutomationProperties.SetName(ModulesContent, SelectedModulePage() is { } page ? Loc.T(page.Value.Title, page.Value.TitleEn) : Loc.T("模组", "Modules"));
        RefreshModulePresentation(); _modulePage?.Refresh(); _moduleExpandedView?.Refresh();
    }

    // The collapsed row while an activity takes it: the activity's compact view in the row's place, as a readout takes it.
    private void RenderModuleCompact(double scale, double contentWidth)
    {
        if (_moduleActivity is not { } entry) return;
        double dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (_moduleCompactView is null)
            _moduleCompactView = new(_app.Modules, entry.ModuleId, ModuleContext, context => entry.Value.CreateView(context, ActivityViewKind.Compact),
                entry.Value is IModuleAsyncActivity asyncActivity ? context => asyncActivity.CreateViewAsync(context, ActivityViewKind.Compact) : null);
        DetachModuleView(_moduleCompactView);
        double row = Math.Max(1, CompactMusicLayout.Whole(24 * scale)), width = SnapDown(Math.Max(1, contentWidth), dpi);
        _moduleCompactView.Width = width; _moduleCompactView.Height = row;
        _moduleCompactView.SetViewport(width, row, Math.Clamp(scale, .75, 2));
        CompactRings.Children.Add(_moduleCompactView);
        _moduleCompactView.SetPresented(IsVisible && !IsSuppressed && !_preview);
        _moduleCompactView.Refresh();
    }
}
