using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;
namespace DeckIsland;

// Settings > Weather & Plan > Weather (WeatherSettingsPage), ported from BrimDeck (SettingsWeather.cs): the place (the current
// location and the saved cities, with the window that adds one), the units and look, the collapsed part and the two alerts.
public sealed partial class SettingsWindow
{
    internal const int WeatherSettingsPage = 19;
    private Window? _addCity;

    // The panel's first-use "选择城市" (App.OpenWeatherAddCity, once this page is shown): the add-city window over it, and the city
    // added there is the one the panel shows. A window already open over the settings is brought forward instead, and nothing is
    // left to open later.
    internal void OpenWeatherAddCity()
    {
        if (FrontDialog() || _page != WeatherSettingsPage) return;
        Dispatcher.BeginInvoke(() => ShowAddCity(true), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void WeatherSettings()
    {
        var state = WeatherData.Load(() => S);
        var lifetime = new CancellationTokenSource();
        void Save() { try { _app.QueueSave(); } catch { } }
        void Notify() { foreach (var deck in _app.Decks) deck.WeatherSelectionChanged(); }

        // ---- 位置 ----
        SectionTitle(Loc.T("天气", "Weather"));
        Group(Toggle(Loc.T("显示天气", "Show weather"), S.WeatherEnabled, value => { Change(s => s.WeatherEnabled = value); Notify(); }));
        SectionTitle(Loc.T("位置", "Location"));
        var located = TextLine("", 11.5, TextSecondary);
        located.TextWrapping = TextWrapping.Wrap;
        // The place and how it was found. Before a location is found while BrimDeck runs, how is not known: the last place alone.
        // When this page's locating fails, it says so, not the place found before.
        bool failed = false;
        void ShowLocated()
        {
            if (failed) { located.Text = Loc.T("无法确定当前位置", "The current location could not be found"); return; }
            var city = state.LocatedCity ?? (state.TrySnapshot(state.AutoKey, out var cached) ? new City(cached.Name, 0, 0) : null);
            string how = WeatherData.LocatedByWindows ? Loc.T("由 Windows 定位确定", "Found by Windows location") : Loc.T("按网络地址估计", "Estimated from the network address");
            bool known = state.LocatedCity is not null || WeatherData.Located;
            if (city is null || City.FirstOf(city.Name) is "" or "当前位置")
            {
                located.Text = state.LocatedCity is not null ? Loc.T("当前位置", "Current location") + " · " + how : Loc.T("尚未定位", "Not located yet");
                return;
            }
            var (name, parent) = WeatherView.PlaceNames(city.Name);
            string place = Loc.T(parent.Length > 0 ? parent + " " + name : name, parent.Length > 0 ? name + ", " + parent : name);
            located.Text = known ? place + " · " + how : place;
        }
        ShowLocated();
        var useLocation = SwitchRow(Loc.T("使用当前位置", "Use current location"), located, S.Weather.UseLocation, value =>
        {
            Change(s => { s.Weather.UseLocation = value; if (!value && s.WeatherSelected < 0 && s.WeatherCities.Count > 0) s.WeatherSelected = 0; });
            Notify();
        });
        var cityRows = new StackPanel();
        var add = ActionButton(Loc.T("添加城市", "Add city"), ShowAddCity);
        add.Style = (Style)FindResource("SettingsOutlineButton");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        var addRow = new Border { Child = add, Padding = new Thickness(0, 10, 0, 10) };
        void FillCities()
        {
            cityRows.Children.Clear();
            var movable = new StackPanel();
            const double height = 45;
            foreach (var city in state.Cities.ToList())
            {
                var row = new Grid { Height = height, Background = Brushes.Transparent };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var grip = new GripHandle { Width = 22, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, HorizontalAlignment = HorizontalAlignment.Left, Child = Grip(TextTertiary) };
                row.Children.Add(grip);
                var levels = City.SplitLevels(city.Name);
                // The name and the levels above it, centred in the row by their ink.
                var words = new StackPanel { Orientation = Orientation.Horizontal };
                var named = new WeatherInkText(TextLine(levels.FirstOrDefault() ?? city.Name, 13, TextPrimary, FontWeights.SemiBold));
                words.Children.Add(named);
                string above = string.Join(" · ", levels.Skip(1).Take(Math.Max(0, levels.Length - 2)));
                if (above.Length > 0)
                {
                    // The levels above, smaller, on the name's baseline.
                    var parent = TextLine(above, 12, TextSecondary); parent.TextTrimming = TextTrimming.CharacterEllipsis;
                    words.Children.Add(new WeatherInkText(parent) { Margin = new Thickness(12, 0, 0, 0), BaselineWith = named });
                }
                Grid.SetColumn(words, 1); row.Children.Add(words);
                var remove = new Button { Style = (Style)FindResource("SettingsGlyphButton"), ToolTip = Loc.T("删除城市", "Remove city"), Width = 28, Height = 28, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
                var cross = Stroke("M 0,0 L 9,9 M 9,0 L 0,9", 9, 9, TextSecondary);
                cross.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
                remove.Content = cross;
                AutomationProperties.SetName(remove, Loc.T("删除 ", "Remove ") + city.Name);
                remove.Click += (_, _) =>
                {
                    int at = state.Cities.IndexOf(city);
                    if (at < 0) return;
                    state.Cities.RemoveAt(at);
                    if (state.Selected == at) state.Selected = S.Weather.UseLocation || state.Cities.Count == 0 ? -1 : 0;
                    else if (state.Selected > at) state.Selected--;
                    Save(); Notify(); FillCities();
                };
                Grid.SetColumn(remove, 2); row.Children.Add(remove);
                var frame = new Border { Child = row, Height = height, Tag = city, RenderTransform = new TranslateTransform(), BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(0, 1, 0, 0), Background = Brushes.Transparent };
                movable.Children.Add(frame);
                AttachDrag(grip, city.Name, () => movable, height, list =>
                {
                    var current = state.Selected >= 0 && state.Selected < state.Cities.Count ? state.Cities[state.Selected] : null;
                    state.Cities = list.Children.OfType<Border>().Select(item => (City)item.Tag).ToList();
                    state.Selected = current is null ? -1 : state.Cities.IndexOf(current);
                    Save(); Notify();
                });
            }
            cityRows.Children.Add(movable);
            add.IsEnabled = state.Cities.Count < DeckSettings.MaxWeatherCities;
            ToolTipService.SetShowOnDisabled(add, true);
            add.ToolTip = add.IsEnabled ? null : Loc.T($"最多保存 {DeckSettings.MaxWeatherCities} 个城市，请先删除一个。", $"At most {DeckSettings.MaxWeatherCities} cities can be saved. Remove one first.");
            addRow.BorderBrush = UI.Brush(_palette.RowDivider); addRow.BorderThickness = new Thickness(0, state.Cities.Count > 0 ? 1 : 0, 0, 0);
        }
        Action fillRows = FillCities;
        _fillWeatherCities = fillRows;
        FillCities();
        var group = new StackPanel();
        group.Children.Add(useLocation);
        group.Children.Add(cityRows);
        group.Children.Add(addRow);
        Target.Children.Add(new Border { Child = group, BorderBrush = UI.Brush(Divider), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 0, 0, 28) });

        var preview = new Border { Height = 64, CornerRadius = new CornerRadius(8), Background = UI.Brush(_palette.Inset), Margin = new Thickness(0, 0, 0, 8), IsHitTestVisible = false };

        // ---- 显示 ----
        SectionTitle(Loc.T("显示", "Display"));
        Group(Row(Loc.T("温度单位", "Temperature unit"), ProfileCombo(Loc.T("温度单位", "Temperature unit"), [Loc.T("摄氏度 °C", "Celsius °C"), Loc.T("华氏度 °F", "Fahrenheit °F")],
                (int)S.Weather.Temperature, index => { Change(s => s.Weather.Temperature = (TemperatureUnit)index); FillPreview(); }, 160)),
            Row(Loc.T("风速单位", "Wind speed unit"), ProfileCombo(Loc.T("风速单位", "Wind speed unit"), [Loc.T("风力等级", "Beaufort scale"), "km/h", "m/s", "mph"],
                (int)S.Weather.Wind, index => Change(s => s.Weather.Wind = (WindUnit)index), 160)),
            Row(Loc.T("天气外观", "Weather look"), ProfileCombo(Loc.T("天气外观", "Weather look"), [Loc.T("简约", "Minimal"), Loc.T("多彩", "Colourful")],
                S.ColourfulWeatherCard ? 1 : 0, index => Change(s => s.ColourfulWeatherCard = index == 1), 160),
                Note(Loc.T("简约使用中性底色；多彩按天气状况给小组件和收起时的图标着色。", "Minimal uses neutral cards and line icons. Colourful tints the widgets and uses colour icons; the big one moves."))));

        // ---- 收起时 ----
        SectionTitle(Loc.T("收起时", "When collapsed"), ActionButton(Loc.T("在“收起外观”中添加天气", "Add weather in Collapsed view"), () => ShowPage(1)));
        AutomationProperties.SetName(preview, Loc.T("收起时的预览", "Preview of the island"));
        // A still preview with invented weather: what the choices below make of the collapsed part.
        void FillPreview()
        {
            var look = PanelTheme.Main;
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var clock = UI.Centered(DateTime.Now.ToString("HH:mm"), 12.5, look.Secondary);
            row.Children.Add(new WeatherInkText(clock) { Height = 16 });
            var (place, words) = MainWindow.CompactWeatherWords(S.Weather, Loc.T("布拉索夫 · 布拉索夫县", "Brașov · Brașov County"), 2, true, 13, 12);
            if (place is not null) row.Children.Add(new WeatherInkText(UI.Centered(place, 12, look.Secondary)) { Height = 16, Margin = new Thickness(14, 0, 0, 0) });
            var icon = MainWindow.WeatherGlyph(2, true, 15, UI.Brush(look.Primary), look.HighContrast, animate: false);
            icon.Margin = new Thickness(place is null ? 14 : 5, 0, 0, 0);
            row.Children.Add(icon);
            row.Children.Add(new WeatherInkText(UI.Centered(words, 12.5, look.Primary)) { Height = 16, Margin = new Thickness(4, 0, 0, 0) });
            preview.Child = new Border
            {
                Background = UI.Brush(look.Hex("surface")), CornerRadius = new CornerRadius(16), Height = 32, Padding = new Thickness(14, 0, 14, 0),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = row
            };
        }
        FillPreview();
        Target.Children.Add(preview);
        Group(Toggle(Loc.T("位置名称", "Place name"), S.Weather.CompactCity, value => { Change(s => s.Weather.CompactCity = value); FillPreview(); }),
            Toggle(Loc.T("天气名称", "Condition"), S.Weather.CompactCondition, value => { Change(s => s.Weather.CompactCondition = value); FillPreview(); }),
            Row(Loc.T("温度", "Temperature"), ProfileCombo(Loc.T("温度", "Temperature"), [Loc.T("实际温度", "Actual"), Loc.T("体感温度", "Feels like")],
                S.Weather.CompactFeelsLike ? 1 : 0, index => { Change(s => s.Weather.CompactFeelsLike = index == 1); FillPreview(); }, 160)));

        // ---- 提醒 ----
        SectionTitle(Loc.T("提醒", "Alerts"));
        Group(SwitchRow(Loc.T("气象预警", "Weather warnings"), Note(Loc.T("罗马尼亚：所选位置发布新的官方 ANM 预警时提醒。", "Romania: notify when ANM issues a new warning for the selected location.")),
                S.Weather.Warnings, value => { Change(s => s.Weather.Warnings = value); Notify(); }),
            SwitchRow(Loc.T("降雨提醒", "Rain alerts"), Note(Loc.T("两小时内将要下雨或下雪时提醒一次。罗马尼亚在没有分钟预报时使用逐小时预报。", "Once when rain or snow is expected within two hours. Romania uses hourly forecasts when 15-minute data is unavailable.")),
                S.Weather.RainAlerts, value => { Change(s => s.Weather.RainAlerts = value); Notify(); }));

        // Where the data comes from.
        var sources = new WrapPanel { Margin = new Thickness(0, 4, 0, 18) };
        var from = TextLine(Loc.T("数据来源", "Data from"), 12, TextTertiary);
        from.VerticalAlignment = VerticalAlignment.Center;
        from.Margin = new Thickness(0, 0, 8, 0);
        sources.Children.Add(from);
        foreach (var (name, url) in new[] { ("Open-Meteo (CC BY 4.0)", Weather.Attribution), ("Meteo România (ANM, CC BY 4.0)", WeatherSources.RomanianWarningAttribution), ("GeoNames", Weather.LocationAttribution), ("BigDataCloud", Weather.AutomaticLocationAttribution) })
        {
            var link = Link(name + " ↗", url); link.FontSize = 12; link.Margin = new Thickness(0, 0, 14, 0);
            sources.Children.Add(link);
        }
        Target.Children.Add(sources);

        // The place found as the page opens: the row under "使用当前位置" says where and how.
        async Task LocateAsync()
        {
            try
            {
                var city = await WeatherData.LocateAsync(S.Weather, lifetime.Token);
                if (lifetime.IsCancellationRequested) return;
                if (city is null) { failed = true; ShowLocated(); return; }
                state.LocatedCity = city;
                ShowLocated();
            }
            catch (Exception) when (!lifetime.IsCancellationRequested) { failed = true; ShowLocated(); }
            catch { }
        }
        if (S.Weather.UseLocation) _ = LocateAsync();
        // The page rebuilt (opened again from the panel, or after a change) sets its own rows first and this one leaves after: only its
        // own rows are let go, or the new page's would no longer be filled when a city is added.
        cityRows.Unloaded += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); if (ReferenceEquals(_fillWeatherCities, fillRows)) _fillWeatherCities = null; };
    }

    // The saved cities' rows of the page on screen, filled again after a city is added.
    private Action? _fillWeatherCities;

    private TextBlock Note(string text)
    {
        var note = TextLine(text, 11.5, TextSecondary);
        note.TextWrapping = TextWrapping.Wrap;
        return note;
    }

    // A switch with its title and a line under it, as the rows with a description are.
    private Grid SwitchRow(string title, TextBlock note, bool value, Action<bool> changed)
    {
        var toggle = new CheckBox { Style = (Style)FindResource("SettingsToggle"), IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(toggle, title);
        toggle.Checked += (_, _) => changed(true); toggle.Unchecked += (_, _) => changed(false);
        return Row(title, toggle, note);
    }

    private void WeatherSizeControls() => PageSizeControls(DeckPage.Weather, Loc.T("天气", "Weather"));
}
