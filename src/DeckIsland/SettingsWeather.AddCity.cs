using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DeckIsland.Core;
namespace DeckIsland;

// The window that adds a city, ported from BrimDeck: the search box (Open-Meteo's place search, Weather.Search), and under it
// the places found, one to a row (the name, the region, the country), the first chosen from the start with "Enter" beside it.
// A click or Enter adds the place, the arrow keys move the choice.
public sealed partial class SettingsWindow
{
    private const double AddCityListHeight = 340, AddCityRow = 50;

    private void ShowAddCity() => ShowAddCity(false);

    // select: the city added becomes the one the panel shows (the panel's first-use "选择城市"; not the page's own "添加城市").
    private void ShowAddCity(bool select)
    {
        if (FrontDialog()) return;
        _addCitySelects = select;
        var shell = SyncDialog(Loc.T("添加城市", "Add city"), 520);
        _addCity = shell.Window;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_app.Lifetime.Token);
        shell.Window.Closed += (_, _) => { stop.Cancel(); _addCity = null; };
        var box = FillAddCity(shell.Body, shell.Window.Close, stop.Token);
        shell.Window.Loaded += (_, _) => box.Focus();
        shell.Window.ShowDialog();
    }

    private bool _addCitySelects;

    // A window of the settings' own that is open over them (adding a city, a key, a mailbox): brought to the front, with the settings
    // under it, when the settings are opened again from the panel or the tray. Whether there was one.
    internal bool FrontDialog()
    {
        if (OwnedWindows.OfType<Window>().LastOrDefault(window => window.IsVisible) is not { } open) return false;
        if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
        open.Activate();
        return true;
    }

    // The window's body. typed and found: words already typed with what was found for them (the README renderer's scenes),
    // searched for nothing.
    private TextBox FillAddCity(StackPanel body, Action close, CancellationToken stop, string typed = "", IReadOnlyList<WeatherCity>? found = null)
    {
        var box = new TextBox { Style = (Style)FindResource("SettingsField"), Height = 34, Padding = new Thickness(30, 0, 30, 1.8), VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, Loc.T("搜索城市", "Search for a city"));
        // The magnifier, 14 across, 10 in from the field's edge.
        var glass = new Path { Data = Geometry.Parse("M 6.4,0.6 A 5.8,5.8 0 1 1 6.39,0.6 Z M 10.6,10.6 L 13.2,13.2"), Width = 14, Height = 14, Stretch = Stretch.None,
            Stroke = UI.Brush(TextTertiary), StrokeThickness = 1.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), IsHitTestVisible = false };
        var turn = new RotateTransform();
        var spinner = new Path { Data = Geometry.Parse("M 8,1.6 A 6.4,6.4 0 1 1 1.6,8"), Stroke = (Brush)FindResource("SettingsAccent"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round,
            Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
            IsHitTestVisible = false, Visibility = Visibility.Collapsed, RenderTransformOrigin = new Point(.5, .5), RenderTransform = turn };
        body.Children.Add(new Grid { Children = { box, glass, spinner } });

        // The rows reach 8 past the field on each side, their words 8 in from their rounded fill. The list keeps its height, so the
        // window does not change size as the results come; what does not fit scrolls, fading at the bottom while there is more.
        var list = new StackPanel();
        var results = new ScrollViewer { Style = (Style)FindResource("SettingsScrollViewer"), Content = list, Height = AddCityListHeight, Focusable = false, Margin = new Thickness(-8, 10, -8, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        results.ScrollChanged += (_, _) => Fade();
        body.Children.Add(results);
        void Fade()
        {
            bool more = results.ScrollableHeight - results.VerticalOffset > 0.5;
            results.OpacityMask = !more ? null : new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, AddCityListHeight - 28), EndPoint = new Point(0, AddCityListHeight),
                GradientStops = { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Transparent, 1) }
            };
        }

        var state = WeatherData.Load(() => S);
        var choices = new List<(WeatherCity Place, Action<bool> Choose, FrameworkElement Face)>();
        int chosen = -1;
        void Searching(bool on)
        {
            spinner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on && Soft.Enabled) turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(750)) { RepeatBehavior = RepeatBehavior.Forever });
            else { turn.BeginAnimation(RotateTransform.AngleProperty, null); turn.Angle = 0; }
        }
        void Message(string text)
        {
            list.Children.Clear(); choices.Clear(); chosen = -1;
            var words = TextLine(text, 12, TextSecondary); words.Margin = new Thickness(8, 8, 8, 0); words.TextWrapping = TextWrapping.Wrap;
            list.Children.Add(words);
            Fade();
        }
        bool Saved(WeatherCity place) => state.Cities.Any(city => city.Latitude == place.Latitude && city.Longitude == place.Longitude
            || string.Equals(city.Name, City.From(place).Name, StringComparison.OrdinalIgnoreCase));
        bool full = state.Cities.Count >= DeckSettings.MaxWeatherCities;
        string fullNote = Loc.T($"最多保存 {DeckSettings.MaxWeatherCities} 个城市，请先删除一个。", $"At most {DeckSettings.MaxWeatherCities} cities can be saved. Remove one first.");

        void Show(IReadOnlyList<WeatherCity> places)
        {
            if (places.Count == 0) { Message(Loc.T("没有找到这个地点", "No place of this name was found")); return; }
            list.Children.Clear(); choices.Clear(); chosen = -1;
            foreach (var place in places) list.Children.Add(Row(place));
            // The first place that can be added is chosen from the start.
            Choose(full ? -1 : choices.FindIndex(choice => !Saved(choice.Place)));
            results.ScrollToTop();
            Dispatcher.BeginInvoke(Fade, System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // A place found: its name and its region, at the right its country or "Added". The chosen one has "Enter" after that.
        FrameworkElement Row(WeatherCity place)
        {
            bool saved = Saved(place);
            var grid = new Grid { Height = AddCityRow };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = TextLine(place.Name, 13, TextPrimary, FontWeights.SemiBold);
            string aboveLine = place.Region is { Length: > 0 } region && !region.Equals(place.Name, StringComparison.OrdinalIgnoreCase) ? region : "";
            var above = aboveLine.Length > 0 ? TextLine(aboveLine, 11.5, TextTertiary) : null;
            grid.Children.Add(TwoLines(name, above));
            var kind = new WeatherInkText(TextLine(saved ? Loc.T("已添加", "Added") : place.Country ?? "", 11.5, TextTertiary)) { Margin = new Thickness(10, 0, 0, 0) };
            Grid.SetColumn(kind, 1); grid.Children.Add(kind);
            var enter = EnterKey();
            enter.Margin = new Thickness(10, 0, 0, 0); enter.Visibility = Visibility.Collapsed;
            Grid.SetColumn(enter, 2); grid.Children.Add(enter);
            var face = Face(grid, place, new Thickness(8, 0, 8, 0));
            AutomationProperties.SetName(face, (saved ? Loc.T("已添加 ", "Added ") : "") + place);
            choices.Add((place, on => enter.Visibility = on ? Visibility.Visible : Visibility.Collapsed, face));
            return face;
        }

        // The rounded fill under the pointer and under the chosen place; a click adds it.
        Border Face(FrameworkElement content, WeatherCity place, Thickness padding)
        {
            var face = new Border { Child = content, Padding = padding, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent };
            if (Saved(place)) return face;
            if (full) { face.Opacity = .5; face.ToolTip = fullNote; return face; }
            face.Cursor = Cursors.Hand;
            face.MouseEnter += (_, _) => Paint(face, true);
            face.MouseLeave += (_, _) => Paint(face, false);
            face.MouseLeftButtonUp += (_, _) => Add(place);
            return face;
        }
        void Paint(Border face, bool hover)
        {
            bool on = hover || chosen >= 0 && chosen < choices.Count && ReferenceEquals(choices[chosen].Face, face);
            if (on) face.SetResourceReference(Border.BackgroundProperty, "SettingsFillHover"); else face.Background = Brushes.Transparent;
        }
        void Choose(int index)
        {
            int before = chosen;
            chosen = index;
            if (before >= 0 && before < choices.Count) { choices[before].Choose(false); Paint((Border)choices[before].Face, choices[before].Face.IsMouseOver); }
            if (index < 0 || index >= choices.Count) return;
            choices[index].Choose(true);
            Paint((Border)choices[index].Face, true);
            choices[index].Face.BringIntoView();
        }

        void Add(WeatherCity place)
        {
            if (Saved(place) || state.Cities.Count >= DeckSettings.MaxWeatherCities) return;
            state.Cities.Add(City.From(place));
            if (_addCitySelects || !S.Weather.UseLocation && state.Selected < 0) state.Selected = state.Cities.Count - 1;
            S.WeatherEnabled = true;
            _app.QueueSave();
            foreach (var deck in _app.Decks) deck.WeatherSelectionChanged();
            _fillWeatherCities?.Invoke();
            close();
        }

        // Up and down move the choice, past the places already added; Enter adds it.
        box.PreviewKeyDown += (_, e) =>
        {
            if (choices.Count == 0 || full) return;
            if (e.Key == Key.Enter) { if (chosen >= 0) Add(choices[chosen].Place); e.Handled = true; return; }
            if (e.Key is not (Key.Down or Key.Up)) return;
            e.Handled = true;
            int next = chosen;
            do next += e.Key == Key.Down ? 1 : -1;
            while (next >= 0 && next < choices.Count && Saved(choices[next].Place));
            if (next >= 0 && next < choices.Count) Choose(next);
        };

        if (found is not null) { box.Text = typed; box.CaretIndex = typed.Length; Show(found); return box; }
        CancellationTokenSource? pending = null;
        box.TextChanged += (_, _) => Search();
        async void Search()
        {
            pending?.Cancel(); pending?.Dispose(); pending = null;
            pending = CancellationTokenSource.CreateLinkedTokenSource(stop);
            var token = pending.Token;
            string words = box.Text.Trim();
            if (words.Length < 2) { list.Children.Clear(); choices.Clear(); chosen = -1; Searching(false); Fade(); return; }
            Searching(true);
            try
            {
                // Once typing stops for 400 ms; new words cancel what is still on its way.
                await Task.Delay(400, token);
                var answer = await Weather.Search(words, Loc.Language == Loc.Chinese, token);
                if (token.IsCancellationRequested) return;
                Show(answer);
            }
            catch (OperationCanceledException) { return; }
            catch { if (!token.IsCancellationRequested) Message(Loc.T("搜索暂时不可用", "Search is unavailable for now")); }
            finally { if (!token.IsCancellationRequested) Searching(false); }
        }
        return box;
    }

    // The "Enter" key: small text in a box with a thin edge, on the field's fill.
    private Border EnterKey()
    {
        var words = TextLine("Enter", 11, TextSecondary);
        var key = new Border { Child = new WeatherInkText(words) { Height = 18 }, Padding = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        key.SetResourceReference(Border.BackgroundProperty, "SettingsInput");
        key.SetResourceReference(Border.BorderBrushProperty, "SettingsBorder");
        return key;
    }

    // A name with a smaller line under it, the two together centred in the row by their ink: the top of the name's glyphs to the
    // bottom of the second line's.
    private static FrameworkElement TwoLines(TextBlock name, TextBlock? under)
    {
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (under is null) return new WeatherInkText(name);
        under.TextTrimming = TextTrimming.CharacterEllipsis;
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, under } };
        var (nameTop, _, nameHeight) = InkLine(name);
        var (_, underBottom, _) = InkLine(under);
        double height = nameHeight + InkLine(under).Height, ink = (nameTop + nameHeight + underBottom) / 2;
        // The stack is centred by its line boxes; moved by the difference so that its ink is centred instead.
        stack.RenderTransform = new TranslateTransform(0, height / 2 - ink);
        return stack;
    }

    // Where one line's glyphs start and end below its top, and the line's height, as the text block lays it out.
    private static (double Top, double Bottom, double Height) InkLine(TextBlock text)
    {
        var formatted = new FormattedText(text.Text.Length == 0 ? "0" : text.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, FontStretches.Normal), text.FontSize, Brushes.Black, 1);
        var bounds = formatted.BuildGeometry(new Point()).Bounds;
        return bounds.IsEmpty ? (0, formatted.Height, formatted.Height) : (bounds.Top, bounds.Bottom, formatted.Height);
    }
}
