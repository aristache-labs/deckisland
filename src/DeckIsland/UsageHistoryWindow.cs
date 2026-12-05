using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgentSpeed.Core;
using AgentSpeed.Core.Monitoring;
using AgentSpeed.Core.Network;
using AgentSpeed.History;
using AgentSpeed.Localization;
using AgentSpeed.Modes;
using AgentSpeed.Presentation.Cost;
using AgentSpeed.Presentation.History;
using AgentSpeed.Presentation.History.Perf;
using AgentSpeed.Presentation.Localization;
using AgentSpeed.Presentation.Settings;
using AgentSpeed.Theme;
using DeckIsland.Core;

namespace DeckIsland;

// The Usage History window: agent-speed's History view (AgentSpeed/History, DESIGN 4b and 12) over the app's own history and
// traffic hubs, in the settings palette and the app's language. One instance; this replaces agent-speed's HistoryController.
internal static class UsageHistoryWindow
{
    private static HistoryWindow? _window;
    private static HistoryViewModel? _model;
    // The window's own choices, kept while the app runs (agent-speed keeps them in its settings).
    private static bool? _includeSubscriptions;
    private static ExecutionModeKind _modeKind = ExecutionModeKind.Effort;
    private static PerfSort? _perfSort;

    // sources: catalog ids; one id opens that source, none or several open every source. days: 1 opens Today, any other count 7 days.
    internal static void Open(App app, IReadOnlyCollection<string>? sources, int? days = null)
    {
        app.EnsureSpeedWatcher();
        var source = sources is { Count: 1 } ? KindOf(sources.First()) : null;
        if (_window is null || _model is null) Create(app);
        _model!.SetSource(source);
        if (days is { } d) _model.SetRange(d == 1 ? HistoryRangeKind.Today : HistoryRangeKind.Days7);
        if (!_window!.IsVisible) _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _model.RefreshLiveDay();
        _window.Activate();
    }

    private static void Create(App app)
    {
        var dark = SettingsPalette.IsDark(app.Settings.Theme);
        var loc = new Localizer(Localizer.LoadEmbeddedTable(), Loc.IsEnglish ? LanguageCodes.En : LanguageCodes.ZhHans);
        LocalizationSource.Instance.Attach(loc);
        var cost = new CostDisplay(loc, rates: Rates(app)) { Settings = CostSettings(app) };
        var model = new HistoryViewModel(app.SpeedHistoryHub, loc, cost, Dispatcher.CurrentDispatcher, include => _includeSubscriptions = include,
            app.SpeedTrafficHub, () => app.Settings.SpeedTrafficIncludeTools, () => Set(app.AvailableSpeedSources()), () => app.SpeedPriceTable,
            ApplicationVersion.Current);
        model.RememberModeKind(_modeKind, kind => _modeKind = kind);
        model.RememberPerfSort(_perfSort, sort => _perfSort = sort);
        var appearance = new CapsuleAppearance(dark, SystemParameters.HighContrast, !SystemParameters.ClientAreaAnimation, Shimmer: true);
        var window = new HistoryWindow(model, appearance, w => Theme(w, new SettingsPalette(dark), loc.LanguageCode))
        {
            Language = AppFonts.XmlLanguageFor(loc.LanguageCode), WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        window.SourceInitialized += (_, _) => Native.SettingsChrome.SetTheme(window, dark);
        window.Closed += (_, _) =>
        {
            model.Dispose();
            if (ReferenceEquals(_window, window)) (_window, _model) = (null, null);
        };
        (_window, _model) = (window, model);
    }

    private static SourceKind? KindOf(string id) => Enum.GetValues<SourceKind>().Cast<SourceKind?>().FirstOrDefault(k => PortMonitor.SourceId(k!.Value) == id);

    private static SourceSet Set(IEnumerable<string> ids) =>
        ids.Select(KindOf).OfType<SourceKind>().Aggregate(SourceSet.Empty, (set, kind) => set.With(kind));

    // Settings > Agent speed > Cost: the converter's currency, the subscription sources and whether they count.
    private static CostSettings CostSettings(App app) => new()
    {
        Currency = app.Settings.ConverterBaseCurrency,
        Subscriptions = Set(app.Settings.SpeedSubscriptions),
        IncludeSubscriptions = app.Settings.SpeedCountSubscriptions,
        HistoryIncludeSubscriptions = _includeSubscriptions,
    };

    // The app's own exchange rates (BNR): units of the converter's currency per US dollar, dated by their last update.
    private static RatesInUse Rates(App app)
    {
        var code = app.Settings.ConverterBaseCurrency;
        var rate = code == "USD" ? null : app.Rates?.Convert(1m, "USD", code);
        return new RatesInUse(rate is { } r ? new Dictionary<string, decimal> { [code] = r } : new Dictionary<string, decimal>(),
            app.Rates?.UpdatedAt?.ToUnixTimeMilliseconds() ?? 0, app.Rates?.UpdatedAt is null ? null : "cursbnr.ro");
    }

    // The resource keys agent-speed's view reads (the Fluent theme's names, which its own controls also use), filled from the settings
    // palette; the Fluent templates give the drop-downs, check box, calendar and menus agent-speed's shape.
    private static void Theme(Window window, SettingsPalette p, string language)
    {
#pragma warning disable WPF0001 // Per-window Fluent theme: experimental in this WPF.
        window.ThemeMode = p.Dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        var resources = window.Resources;
        void Brush(string key, string colour, double opacity = 1)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour)) { Opacity = opacity };
            brush.Freeze();
            resources[key] = brush;
        }
        Brush("TextFillColorPrimaryBrush", p.Primary); Brush("TextFillColorSecondaryBrush", p.Secondary);
        Brush("TextFillColorTertiaryBrush", p.Tertiary); Brush("TextFillColorDisabledBrush", p.Tertiary, 0.6);
        Brush("SubtleFillColorSecondaryBrush", p.Dark ? "#25252B" : "#E8E9EF"); Brush("SubtleFillColorTertiaryBrush", p.Dark ? "#363640" : "#DDDFE8");
        Brush("ControlAltFillColorSecondaryBrush", p.Inset);
        Brush("CardBackgroundFillColorDefaultBrush", p.Card); Brush("CardStrokeColorDefaultBrush", p.Divider);
        Brush("DividerStrokeColorDefaultBrush", p.Divider);
        Brush("ControlFillColorDefaultBrush", p.Input); Brush("ControlStrokeColorDefaultBrush", p.Border); Brush("ControlElevationBorderBrush", p.Border);
        Brush("AccentFillColorDefaultBrush", p.Dark ? "#348AEB" : "#2374DE"); Brush("AccentTextFillColorPrimaryBrush", p.Link);
        Brush("KeyboardFocusBorderColorBrush", p.Primary);
        Brush("SystemFillColorCriticalBrush", p.Negative); Brush("SystemFillColorSuccessBrush", p.Positive);
        Brush("SystemFillColorCautionBrush", p.Dark ? "#FCE100" : "#9D5D00");
        Brush("FlyoutBackground", p.Popup); Brush("FlyoutBorderBrush", p.Border);
        Brush("ToolTipBackgroundBrush", p.Popup); Brush("ToolTipBorderBrush", p.Border); Brush("ToolTipForegroundBrush", p.Primary);
        AppFonts.Apply(resources, language);
        window.Background = UI.Brush(p.Surface);
    }
}
