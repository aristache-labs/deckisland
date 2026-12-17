using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

internal static class DockReplacementPreview
{
    public const string Switch = "--preview-dock";

    public static void Run()
    {
        // A regular WPF window in its own application lifetime. It reads the saved Dock settings but never writes them, and owns no shell services.
        var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        application.Run(CreateWindow(SavedSettings()));
    }

    // The Dock settings DeckIsland saved (App: %LOCALAPPDATA%\DeckIsland), read only: the preview's changes are never written.
    // Crest's defaults when there are none or they cannot be read.
    private static DockReplacementSettings SavedSettings()
    {
        var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckIsland");
        try { return new DockReplacementSettingsStore(folder).Load(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return new(); }
    }

    public static void RunSettings(string directory)
    {
        Loc.Use(Loc.English);
        var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        application.Resources["DeckIslandToolTip"] = new Style(typeof(ToolTip));
        var session = new DockReplacementSession(directory);
        var window = new Window
        {
            Title = "DeckIsland Dock Settings Preview",
            Width = 760,
            Height = 750,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        window.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/DeckIsland;component/SettingsResources.xaml", UriKind.Relative),
        });
        var palette = new SettingsPalette(SettingsPalette.IsDark(SettingsTheme.System));
        palette.Apply(window.Resources);
        window.SetResourceReference(Control.BackgroundProperty, "SettingsSurface");
        window.SetResourceReference(Control.ForegroundProperty, "SettingsTextPrimary");
        // Use the same editor and settings styles in this isolated WPF application.
        var editor = new DockReplacementEditor(session, () => new DockSettingsStore(directory).Load(), null,
            () => MessageBox.Show(window, "Restore replacement Dock defaults?", window.Title,
                MessageBoxButton.OKCancel) == MessageBoxResult.OK);
        window.Content = new ScrollViewer { Content = editor, Padding = new Thickness(24), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        window.Closed += (_, _) => session.Flush();
        application.Run(window);
    }

    private static Window CreateWindow(DockReplacementSettings settings)
    {
        var content = new DockPanel();
        var heading = new StackPanel { Margin = new Thickness(24, 20, 24, 16) };
        DockPanel.SetDock(heading, Dock.Top);
        content.Children.Add(heading);
        heading.Children.Add(new TextBlock
        {
            Text = "DeckIsland Dock preview",
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
        });
        heading.Children.Add(new TextBlock
        {
            Text = "Your saved Dock settings on a sample desktop. Changes here are not saved.",
            Margin = new Thickness(0, 6, 0, 0),
        });

        // The client area represents a display's bounds. Its layout stays in logical units across DPI changes.
        var desktop = new Grid();
        var darkScene = new DockPreviewScene(false);
        var lightScene = new DockPreviewScene(true);
        bool lightBackdrop = false;
        bool highContrast = false;
        int appCount = 3;
        DockFit? lastFit = null;
        var lensControls = new WrapPanel { Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
        var controls = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        heading.Children.Add(controls);
        AddChoice("Shape", settings.Shape, value => settings.Shape = value);
        AddChoice("Position", settings.Edge, value => settings.Edge = value);
        AddSize("Height", settings.Height, DockReplacementLayout.MinHeight, DockReplacementLayout.MaxHeight,
            value => settings.Height = value);
        AddSize("Icon size", settings.IconSize, DockReplacementLayout.MinIconSize, DockReplacementLayout.MaxIconSize,
            value => settings.IconSize = value);
        AddSize("Widget size", settings.WidgetScale, DockReplacementLayout.MinWidgetScale, DockReplacementLayout.MaxWidgetScale,
            value => settings.WidgetScale = value, "%");
        AddSize("Sample apps", appCount, 0, 40, value => appCount = value);
        var weather = new CheckBox
        {
            Content = "Weather sample",
            IsChecked = settings.Zones.Right.Contains("weather"),
            Margin = new Thickness(0, 6, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        weather.Checked += (_, _) =>
        {
            settings.Zones = DockReplacementItems.Add(settings.Zones, "weather", DockZone.Right);
            DrawBar();
        };
        weather.Unchecked += (_, _) =>
        {
            settings.Zones = DockReplacementItems.Remove(settings.Zones, "weather");
            DrawBar();
        };
        controls.Children.Add(weather);

        controls = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        heading.Children.Add(controls);
        AddChoice("Background", settings.Background, value => settings.Background = value);
        AddChoice("Glass", settings.Glass, value => settings.Glass = value,
            value => value == DockBarGlass.LiquidGlassPlus ? "Liquid Glass +" : value.ToString(), width: 120);
        AddSize("Transparency", settings.Transparency, 0, 100, value => settings.Transparency = value, "%");
        AddChoice("App mark", settings.Indicator, value => settings.Indicator = value,
            value => value == DockIndicator.LargeDot ? "Large dot" : value.ToString());
        AddChoice("Start icon", settings.StartIcon, value => settings.StartIcon = value);
        AddToggle("Light backdrop", value => lightBackdrop = value);
        AddToggle("High contrast", value => highContrast = value);

        controls = lensControls;
        heading.Children.Add(controls);
        AddSize("Refraction", settings.GlassRefraction, 0, 200, value => settings.GlassRefraction = value, "%");
        AddSize("Frost", settings.GlassFrost, 0, 200, value => settings.GlassFrost = value, "%");
        AddSize("Rim light", settings.GlassRim, 0, 200, value => settings.GlassRim = value, "%");

        DrawBar();
        desktop.SizeChanged += (_, _) => DrawBar();
        content.Children.Add(desktop);
        var window = new Window
        {
            Title = "DeckIsland Dock Preview",
            Content = content,
            Width = Math.Min(1200, SystemParameters.WorkArea.Width),
            Height = 520,
            MinWidth = 540,
            MinHeight = 450,
            UseLayoutRounding = true,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        SystemParameters.StaticPropertyChanged += SystemAppearanceChanged;
        window.Closed += (_, _) => SystemParameters.StaticPropertyChanged -= SystemAppearanceChanged;
        return window;

        void SystemAppearanceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
            window.Dispatcher.BeginInvoke(DrawBar);

        void DrawBar()
        {
            lensControls.Visibility = settings.Glass == DockBarGlass.LiquidGlassPlus ? Visibility.Visible : Visibility.Collapsed;
            var scene = lightBackdrop ? lightScene : darkScene;
            desktop.Background = new ImageBrush(scene.Image) { Stretch = Stretch.Fill };
            desktop.Children.Clear();
            var bar = new DockReplacementBar(settings, desktop, scene, highContrast, zones =>
            {
                settings.Zones = zones;
                DrawBar();
            }, lastFit, appCount);
            lastFit = bar.Fit;
            desktop.Children.Add(bar);
        }

        void AddToggle(string name, Action<bool> change)
        {
            var toggle = new CheckBox { Content = name, Margin = new Thickness(0, 6, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            toggle.Checked += (_, _) => { change(true); DrawBar(); };
            toggle.Unchecked += (_, _) => { change(false); DrawBar(); };
            controls.Children.Add(toggle);
        }

        void AddChoice<T>(string name, T initial, Action<T> change, Func<T, string>? display = null, int width = 94) where T : struct, Enum
        {
            var input = new ComboBox { Width = width };
            foreach (T value in Enum.GetValues<T>())
                input.Items.Add(new ComboBoxItem { Tag = value, Content = display?.Invoke(value) ?? value.ToString(), IsSelected = value.Equals(initial) });
            input.SelectionChanged += (_, _) =>
            {
                if (input.SelectedItem is not ComboBoxItem { Tag: T selected }) return;
                change(selected);
                DrawBar();
            };
            AddControl(name, input);
        }

        void AddSize(string name, int initial, int min, int max, Action<int> change, string unit = "")
        {
            var input = new Slider
            {
                Width = 112, Minimum = min, Maximum = max, Value = initial, TickFrequency = 1,
                IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 4,
            };
            var label = AddControl(name, input);
            label.Content = $"{name} ({initial}{unit})";
            input.ValueChanged += (_, args) =>
            {
                int value = (int)args.NewValue;
                label.Content = $"{name} ({value}{unit})";
                change(value);
                DrawBar();
            };
        }

        Label AddControl(string name, Control input)
        {
            AutomationProperties.SetName(input, name);
            var label = new Label { Content = name, Target = input, Padding = new Thickness(0, 0, 0, 4) };
            var group = new StackPanel { Margin = new Thickness(0, 0, 16, 8) };
            group.Children.Add(label);
            group.Children.Add(input);
            controls.Children.Add(group);
            return label;
        }
    }
}
