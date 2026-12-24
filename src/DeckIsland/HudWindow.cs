using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// The readout under the collapsed island (volume, brightness, a lock key...): a pill at the top of the screen that never takes
// focus, in the panel theme's colors. The same message key updates it in place. Clicks go through it, except to a readout that opens a file.
internal sealed class HudWindow : Window
{
    private const int GwlExStyle = -20, NoActivate = 0x08000000, ToolWindow = 0x80, Transparent = 0x20;
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);

    private static readonly Dictionary<HudIcon, string> Icons = new()
    {
        [HudIcon.Volume] = "M2,8 H5 L9,4.5 V15.5 L5,12 H2 Z M12,7 Q14.5,10 12,13 M14.5,4.5 Q19,10 14.5,15.5",
        [HudIcon.Muted] = "M2,8 H5 L9,4.5 V15.5 L5,12 H2 Z M12.5,7.5 L18,12.5 M18,7.5 L12.5,12.5",
        [HudIcon.Brightness] = "M10,6 A4,4 0 1 0 10.01,6 M10,1 V3 M10,17 V19 M1,10 H3 M17,10 H19 M3.6,3.6 L5,5 M15,15 L16.4,16.4 M3.6,16.4 L5,15 M15,5 L16.4,3.6",
        [HudIcon.Battery] = "M2,6 H15 V14 H2 Z M15,8.5 H17.5 V11.5 H15",
        [HudIcon.Charging] = "M2,6 H15 V14 H2 Z M15,8.5 H17.5 V11.5 H15 M9.5,7.5 L7,10.5 H10.5 L8.5,13.5",
        [HudIcon.Bluetooth] = "M5,6 L14,14 L9.5,18 V2 L14,6 L5,14",
        [HudIcon.Lock] = "M10,2 L17,10 H13 V16 H7 V10 H3 Z",
        [HudIcon.Download] = "M10,3 V12 M6,8.5 L10,12.5 L14,8.5 M3,16 H17",
        [HudIcon.NumLock] = "M7.5,3 L6,17 M14,3 L12.5,17 M3.5,7.5 H17 M3,12.5 H16.5",
        [HudIcon.ScrollLock] = "M10,3 V17 M6.5,6.5 L10,3 L13.5,6.5 M6.5,13.5 L10,17 L13.5,13.5",
        [HudIcon.Mic] = "M10,2.5 A2.5,2.5 0 0 1 12.5,5 V10 A2.5,2.5 0 0 1 7.5,10 V5 A2.5,2.5 0 0 1 10,2.5 Z M5,9.5 A5,5 0 0 0 15,9.5 M10,14.5 V17.5",
        [HudIcon.MicOff] = "M10,2.5 A2.5,2.5 0 0 1 12.5,5 V10 A2.5,2.5 0 0 1 7.5,10 V5 A2.5,2.5 0 0 1 10,2.5 Z M5,9.5 A5,5 0 0 0 15,9.5 M10,14.5 V17.5 M3,3 L17,17",
        [HudIcon.Camera] = "M2.5,5.5 H12.5 V14.5 H2.5 Z M12.5,8.5 L17.5,6 V14 L12.5,11.5",
        [HudIcon.CameraOff] = "M2.5,5.5 H12.5 V14.5 H2.5 Z M12.5,8.5 L17.5,6 V14 L12.5,11.5 M3,3 L17,17",
        [HudIcon.Cancel] = "M5,5 L15,15 M15,5 L5,15",
        [HudIcon.Done] = "M4,10 L8.5,14.5 L16,6",
        [HudIcon.PowerMode] = "M3,13 A7,7 0 0 1 17,13 M10,13 L13.5,8.5 M5,13 H6.5 M13.5,13 H15",
        [HudIcon.Network] = "M2.5,8 A11,11 0 0 1 17.5,8 M5,11 A7.5,7.5 0 0 1 15,11 M7.5,14 A4,4 0 0 1 12.5,14 M10,16.5 V16.6",
        [HudIcon.NetworkOff] = "M2.5,8 A11,11 0 0 1 17.5,8 M5,11 A7.5,7.5 0 0 1 15,11 M7.5,14 A4,4 0 0 1 12.5,14 M3,3 L17,17",
        [HudIcon.Airplane] = "M10,2 V8 L17,12 V13.5 L10,11.5 V15.5 L12.5,17 V18 L10,17.3 L7.5,18 V17 L10,15.5 V11.5 L3,13.5 V12 L10,8 Z",
        [HudIcon.Speaker] = "M5,2.5 H15 V17.5 H5 Z M10,12 A2.5,2.5 0 1 0 10.01,12 M10,5.5 V5.6",
        [HudIcon.Display] = "M2,3.5 H18 V13.5 H2 Z M7,17 H13 M10,13.5 V17",
        [HudIcon.Insert] = "M3,5 H17 V15 H3 Z M7,8 V12 M10,8 V12 M13,8 V12",
        [HudIcon.DoNotDisturb] = "M15.5,12.5 A6.5,6.5 0 1 1 7.5,4.5 A5,5 0 0 0 15.5,12.5 Z",
        [HudIcon.Break] = "M4,8 H16 V13 A4,4 0 0 1 12,17 H8 A4,4 0 0 1 4,13 Z M16,9.5 H17.5 A2,2 0 0 1 17.5,13.5 H16 M8,3 V5.5 M12,3 V5.5",
        [HudIcon.Copy] = "M7,7 H16 V17 H7 Z M4,13 V3.5 H13",
        [HudIcon.Phone] = "M6.5,2 H13.5 A1.5,1.5 0 0 1 15,3.5 V16.5 A1.5,1.5 0 0 1 13.5,18 H6.5 A1.5,1.5 0 0 1 5,16.5 V3.5 A1.5,1.5 0 0 1 6.5,2 Z M9,15.5 H11",
        [HudIcon.Headphones] = "M3,13 V10 A7,7 0 0 1 17,10 V13 M3,12 H5.5 V17 H4 A1,1 0 0 1 3,16 Z M17,12 H14.5 V17 H16 A1,1 0 0 1 17,16 Z",
        [HudIcon.Notice] = "M3.5,14.5 C6,12.5 5.5,11.5 5.5,8.5 A4.5,4.5 0 0 1 14.5,8.5 C14.5,11.5 14,12.5 16.5,14.5 Z M8,17 A2,2 0 0 0 12,17"
    };

    internal static Geometry IconGeometry(HudIcon icon) => Geometry.Parse(Icons[icon]);

    private readonly DispatcherTimer _hide = new();
    private readonly Border _pill = new() { CornerRadius = new CornerRadius(0, 0, 18, 18), Padding = new Thickness(16, 0, 16, 0), Height = 38 };
    private readonly ContentControl _icon = new() { VerticalAlignment = VerticalAlignment.Center, IsTabStop = false };
    private readonly TextBlock _text = new() { FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
    private readonly Grid _bar = new() { Height = 7, MinWidth = 120, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3.5) };
    private readonly Border _track = new() { CornerRadius = new CornerRadius(3.5) };
    private readonly Ellipse _dot = new() { Width = 9, Height = 9, StrokeThickness = 1.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _figure = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
    private string _key = "";
    private readonly DockPanel _row;
    // A notification: the app's picture, the title and the message under it, in place of the row.
    private readonly Image _picture = new() { Width = 36, Height = 36, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
    private readonly TextBlock _title = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _body = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DockPanel _card = new() { LastChildFill = true, Visibility = Visibility.Collapsed };
    private readonly StackPanel _lines = new() { VerticalAlignment = VerticalAlignment.Center };

    private HudMessage? _message;

    internal HudWindow(Action<HudMessage> open)
    {
        MouseLeftButtonUp += (_, _) => { if (_message is { OpenPath: not null } message && _key == message.Key) open(message); };
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false;
        Topmost = true; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Focusable = false; Width = 300; Height = 38;
        SizeToContent = SizeToContent.Manual; Opacity = 0;
        var row = _row = new DockPanel { LastChildFill = true };
        _icon.Margin = new Thickness(0, 0, 11, 0);
        DockPanel.SetDock(_icon, Dock.Left);
        row.Children.Add(_icon);
        _figure.Margin = _dot.Margin = new Thickness(52, 0, 0, 0);
        DockPanel.SetDock(_figure, Dock.Right);
        DockPanel.SetDock(_dot, Dock.Right);
        DockPanel.SetDock(_bar, Dock.Right);
        _bar.Margin = new Thickness(20, 0, 0, 0);
        _bar.Children.Add(_track); _bar.Children.Add(_fill);
        row.Children.Add(_figure); row.Children.Add(_dot); row.Children.Add(_bar); row.Children.Add(_text);
        DockPanel.SetDock(_picture, Dock.Left);
        _card.Children.Add(_picture);
        _card.Children.Add(_lines);
        var both = new Grid();
        both.Children.Add(row); both.Children.Add(_card);
        _pill.Child = both;
        Content = _pill;
        // The fill follows the track's width, whatever it is laid out at.
        _bar.SizeChanged += (_, _) => SetFill(_level);
        SourceInitialized += (_, _) => ApplyStyle();
        _hide.Tick += (_, _) => Dismiss();
    }

    private void ApplyStyle()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        int style = GetWindowLong(handle, GwlExStyle) | NoActivate | ToolWindow;
        SetWindowLong(handle, GwlExStyle, _message?.OpenPath is null ? style | Transparent : style & ~Transparent);
    }

    private double _level;

    // limitSeconds: the most a card whose text scrolls stays (DeckSettings.NotificationScrollSeconds).
    internal void Present(HudMessage message, PanelLook look, int limitSeconds = 10)
    {
        _message = message;
        Cursor = message.OpenPath is null ? null : System.Windows.Input.Cursors.Hand;
        ApplyStyle();
        _pill.Background = UI.Brush(look.Hex("surface"));
        var ink = UI.Brush(look.Primary);
        _text.Foreground = ink;
        _figure.Foreground = UI.Brush(message.FigureColor ?? look.Secondary);
        _track.Background = UI.Brush(look.Hex("track"));
        _fill.Background = UI.Brush(look.Hex("accent"));
        _icon.Content = HudGlyph.Create(message, look, 17, 1);
        bool card = message.Body is { Length: > 0 };
        _row.Visibility = card ? Visibility.Collapsed : Visibility.Visible;
        _card.Visibility = card ? Visibility.Visible : Visibility.Collapsed;
        double width = card ? 380 : 300, scale = TextScales.Combined(1, TextScale.Factor);
        _pill.Height = card ? 62 : 38;
        Width = width * scale; Height = _pill.Height * scale;
        UI.Scale(_pill, scale);
        _pill.CornerRadius = new CornerRadius(0, 0, card ? 20 : 18, card ? 20 : 18);
        if (card)
        {
            _title.Text = message.Text; _title.Foreground = ink;
            _body.Text = message.Body; _body.Foreground = UI.Brush(look.Secondary);
            _picture.Source = null;
            if (message.Picture is { Length: > 0 } bytes)
            {
                try
                {
                    var image = new System.Windows.Media.Imaging.BitmapImage();
                    image.BeginInit();
                    image.StreamSource = new System.IO.MemoryStream(bytes);
                    image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    image.EndInit();
                    image.Freeze();
                    _picture.Source = image;
                }
                catch (Exception error) when (error is NotSupportedException or System.IO.IOException or InvalidOperationException) { }
            }
            _picture.Visibility = _picture.Source is null ? Visibility.Collapsed : Visibility.Visible;
            // The room the lines have: the card less its padding and the picture.
            double room = width - _pill.Padding.Left - _pill.Padding.Right - (_picture.Visibility == Visibility.Visible ? _picture.Width + _picture.Margin.Right : 0);
            double held = message.Hold?.TotalSeconds ?? 0;
            _lines.Children.Clear();
            var (titleView, titleHold) = HudLines.Fit(_title, room, 1, held, limitSeconds, 0);
            var (bodyView, bodyHold) = HudLines.Fit(_body, room, 1, held, limitSeconds, 0);
            _lines.Children.Add(titleView); _lines.Children.Add(bodyView);
            if (Math.Max(titleHold, bodyHold) > held) message = message with { Hold = TimeSpan.FromSeconds(Math.Max(titleHold, bodyHold)) };
        }
        _text.Text = message.Text;
        _bar.Visibility = message.Level is null ? Visibility.Collapsed : Visibility.Visible;
        // Without text the bar is the readout and takes the whole row; with text it sits at the right.
        bool textless = message.Text.Length == 0 && message.Level is not null;
        _row.Children.Remove(_bar); _row.Children.Remove(_text);
        if (textless) { _text.Visibility = Visibility.Collapsed; _row.Children.Add(_text); _row.Children.Add(_bar); DockPanel.SetDock(_bar, Dock.Left); _bar.HorizontalAlignment = HorizontalAlignment.Stretch; _bar.MinWidth = 0; }
        else { _text.Visibility = Visibility.Visible; DockPanel.SetDock(_bar, Dock.Right); _bar.HorizontalAlignment = HorizontalAlignment.Left; _bar.MinWidth = 120; _row.Children.Add(_bar); _row.Children.Add(_text); }
        _dot.Visibility = message.On is null ? Visibility.Collapsed : Visibility.Visible;
        _figure.Visibility = message.Figure is null ? Visibility.Collapsed : Visibility.Visible;
        _figure.Text = message.Figure ?? "";
        if (message.On is { } on)
        {
            _dot.Fill = on ? UI.Brush(look.Hex("accent")) : Brushes.Transparent;
            _dot.Stroke = on ? UI.Brush(look.Hex("accent")) : UI.Brush(look.Secondary);
        }
        _level = Math.Clamp(message.Level ?? 0, 0, 1);
        SetFill(_level);
        AutomationProperties.SetName(this, (message.Text.Length > 0 ? message.Text : message.Label ?? "") + (message.Figure is null ? "" : " " + message.Figure));
        Left = SystemParameters.PrimaryScreenWidth / 2 - Width / 2;
        Top = 0;
        if (!IsVisible) Show();
        if (_key != message.Key || Opacity < 1) BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        _key = message.Key;
        _hide.Stop();
        // A held message (a download in progress) stays until Clear; the others go after their hold.
        if (message.Hold is { } hold && hold > TimeSpan.Zero) { _hide.Interval = hold; _hide.Start(); }
    }

    private void SetFill(double level) => _fill.Width = Math.Max(0, _bar.ActualWidth * level);

    internal void Clear(string key)
    {
        if (_key == key) Dismiss();
    }

    private void Dismiss()
    {
        _hide.Stop();
        _key = "";
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) => { if (_key == "") Hide(); };
        BeginAnimation(OpacityProperty, fade);
    }
}
