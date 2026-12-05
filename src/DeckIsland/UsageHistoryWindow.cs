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
        var (window, model) = Build(app.SpeedHistoryHub, app.SpeedTrafficHub, SettingsPalette.IsDark(app.Settings.Theme), CostSettings(app), Rates(app),
            () => app.Settings.SpeedTrafficIncludeTools, () => Set(app.AvailableSpeedSources()), () => app.SpeedPriceTable, reduceMotion: null);
        // Settings > Agent speed > Cost and the converter's rates can change while the window is open; the app raises no event for them.
        var follow = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => FollowCost(app, model.Money.Display), window.Dispatcher);
        window.Closed += (_, _) =>
        {
            follow.Stop();
            if (ReferenceEquals(_window, window)) (_window, _model) = (null, null);
        };
        (_window, _model) = (window, model);
    }

    // reduceMotion: null follows Windows' animation setting.
    private static (HistoryWindow Window, HistoryViewModel Model) Build(HistoryHub hub, AgentSpeed.Core.Traffic.TrafficHub traffic, bool dark,
        CostSettings costSettings, RatesInUse rates, Func<bool> includeTools, Func<SourceSet> enabled, Func<AgentSpeed.Core.Pricing.PriceTable> prices,
        bool? reduceMotion)
    {
        var loc = new Localizer(Localizer.LoadEmbeddedTable(), Loc.IsEnglish ? LanguageCodes.En : LanguageCodes.ZhHans);
        LocalizationSource.Instance.Attach(loc);
        var cost = new CostDisplay(loc, rates: rates) { Settings = costSettings };
        var model = new HistoryViewModel(hub, loc, cost, Dispatcher.CurrentDispatcher, include => _includeSubscriptions = include, traffic, includeTools,
            enabled, prices, ApplicationVersion.Current);
        model.RememberModeKind(_modeKind, kind => _modeKind = kind);
        model.RememberPerfSort(_perfSort, sort => _perfSort = sort);
        var appearance = new CapsuleAppearance(dark, SystemParameters.HighContrast, reduceMotion ?? !SystemParameters.ClientAreaAnimation, Shimmer: true);
        var window = new HistoryWindow(model, appearance, w => Theme(w, new SettingsPalette(dark), loc.LanguageCode))
        {
            Language = AppFonts.XmlLanguageFor(loc.LanguageCode), WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        window.SourceInitialized += (_, _) => Native.SettingsChrome.SetTheme(window, dark);
        window.Closed += (_, _) => model.Dispose();
        return (window, model);
    }

    // Developer option, after agent-speed's --preview-history: the window alone, over generated days or over a copy of a history store
    // (the copy is analysed and written to, the original is never opened). Arguments: [dark|light] [en|zh] [width] [height] [store copy]
    // [out.png]; with a PNG path the window is saved there once the history is ready, and the program exits.
    internal static void Preview(string[] args)
    {
        string? Arg(int i) => i < args.Length && args[i] != "-" ? args[i] : null;
        var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        Loc.Use(Arg(1) == "zh" ? Loc.Chinese : Loc.English);
        var hub = new HistoryHub(SynchronizationContext.Current);
        HistoryService? service = null;
        if (Arg(4) is { } store)
        {
            service = new HistoryService(hub, new MonitorConfiguration(Enum.GetValues<SourceKind>().ToHashSet(), PortMonitor.DefaultRoots), store,
                new AgentSpeed.Core.Pricing.PriceBook());
            hub.RefreshHandler = service.Refresh;
            service.Start();
        }
        else hub.Publish(HistoryState.Ready(DateTimeOffset.Now), PreviewHistory.Days());
        var png = Arg(5);
        var (window, _) = Build(hub, new AgentSpeed.Core.Traffic.TrafficHub(), Arg(0) != "light", new CostSettings(), new RatesInUse(null, AgentSpeed.Core.Money.CurrencyTable.Bundled.FallbackRates),
            () => true, () => SourceSet.Everything, () => AgentSpeed.Core.Pricing.PriceBook.Bundled, reduceMotion: png is not null);
        if (double.TryParse(Arg(2), out var width)) window.Width = width;
        if (double.TryParse(Arg(3), out var height)) window.Height = height;
        window.Closed += (_, _) => service?.Dispose();
        if (png is not null)
        {
            var saved = false;
            void Save()
            {
                if (saved || hub.State.Kind is not (HistoryStateKind.Ready or HistoryStateKind.Failed)) return;
                saved = true;
                // A name ending in -hover.png shows the chart's hover card first, through the chart's own keys (the real pointer is not moved).
                if (png.EndsWith("-hover.png", StringComparison.OrdinalIgnoreCase) && PresentationSource.FromVisual(window.Chart) is { } source)
                {
                    System.Windows.Input.Keyboard.Focus(window.Chart);
                    foreach (var key in new[] { System.Windows.Input.Key.End, System.Windows.Input.Key.Left, System.Windows.Input.Key.Left })
                        window.Chart.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, 0, key)
                            { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
                }
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    // A name ending in -page.png saves the whole scrolled page instead of the window.
                    var content = png.EndsWith("-page.png", StringComparison.OrdinalIgnoreCase) ? (FrameworkElement)window.PageScroller.Content : (FrameworkElement)window.Content;
                    var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(content.ActualWidth * scale), (int)(content.ActualHeight * scale),
                        96 * scale, 96 * scale, PixelFormats.Pbgra32);
                    var page = new DrawingVisual();
                    using (var dc = page.RenderOpen()) dc.DrawRectangle(window.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
                    bitmap.Render(page);
                    bitmap.Render(content);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(bitmap) } };
                    using (var file = System.IO.File.Create(png)) encoder.Save(file);
                    window.Close();
                };
                timer.Start();
            }
            hub.Changed += (_, _) => window.Dispatcher.BeginInvoke(Save);
            window.ContentRendered += (_, _) => Save();
        }
        application.Run(window);
    }

    // The cost settings and rates as they are now; unchanged ones are left alone, so the window recomputes only on a real change.
    private static void FollowCost(App app, CostDisplay cost)
    {
        var settings = CostSettings(app) with { HistoryIncludeSubscriptions = cost.Settings.HistoryIncludeSubscriptions };
        if (settings != cost.Settings) cost.Settings = settings;
        var rates = Rates(app);
        if (rates.DateMs != cost.Rates.DateMs || rates.Rate(settings.Currency) != cost.Rates.Rate(settings.Currency)) cost.Rates = rates;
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
        var resources = window.Resources;
        resources.MergedDictionaries.Insert(0, new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{(p.Dark ? "Dark" : "Light")}.xaml")
        });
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
