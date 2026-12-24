using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using DeckIsland.Native;
using Path = System.Windows.Shapes.Path;

namespace DeckIsland;

// The Quick Settings panel's own controls, after Crest's: a pill button (a quiet fill, or the accent for the action a row asks for)
// and the password field, a dark rounded box whose edge takes the accent while it has the keyboard. Drawn from templates so their
// hover, press, focus and disabled states come with them.
internal sealed partial class DockReplacementBar
{
    private static string Hex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
    private string InkHex(byte alpha) => Hex(((SolidColorBrush)PanelInk).Color with { A = alpha });
    private Color AccentColor => _highContrast ? SystemColors.HighlightColor : PanelTheme.ColorOf("accent");

    private ControlTemplate? _pillTemplate, _pillPrimary;

    private ControlTemplate PillTemplate(bool primary, Color? tint = null)
    {
        var accent = tint ?? AccentColor;
        string rest = primary ? Hex(accent) : InkHex(0x24), hover = primary ? Hex(Lighter(accent)) : InkHex(0x33), press = primary ? Hex(accent) : InkHex(0x1A);
        if (_highContrast) (rest, hover, press) = ("Transparent", Hex(SystemColors.HighlightColor), Hex(SystemColors.HighlightColor));
        return (ControlTemplate)XamlReader.Parse($"""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
              <Border x:Name="Pill" Background="{rest}" CornerRadius="14" Padding="14,0" MinHeight="28" BorderThickness="{(_highContrast ? 1 : 0)}" BorderBrush="{Hex(SystemColors.WindowTextColor)}">
                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Pill" Property="Background" Value="{hover}" /></Trigger>
                <Trigger Property="IsPressed" Value="True"><Setter TargetName="Pill" Property="Background" Value="{press}" /><Setter TargetName="Pill" Property="Opacity" Value="0.85" /></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Pill" Property="BorderThickness" Value="2" /><Setter TargetName="Pill" Property="BorderBrush" Value="{InkHex(0xFF)}" /></Trigger>
                <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Pill" Property="Opacity" Value="0.45" /></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
    }

    private static Color Lighter(Color c) => Color.FromRgb((byte)Math.Min(255, c.R + 24), (byte)Math.Min(255, c.G + 24), (byte)Math.Min(255, c.B + 24));

    /// <summary>A pill button: quiet, or <paramref name="primary"/> in the accent for the one action a row asks for.</summary>
    private Button PillButton(string text, Action click, bool primary = false, Color? tint = null)
    {
        if (tint is not null) primary = true;
        var template = tint is not null ? PillTemplate(true, tint) : primary ? _pillPrimary ??= PillTemplate(true) : _pillTemplate ??= PillTemplate(false);
        var button = new Button
        {
            Template = template, Height = 28, VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand,
            Content = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = !primary || _highContrast ? QuickInk : tint is null ? OnQuickAccent : Brushes.White },
        };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The password field: a dark rounded box, its hint inside until something is typed, the accent edge while focused.</summary>
    private PasswordBox QuickPassword(string hint)
    {
        var template = (ControlTemplate)XamlReader.Parse($"""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="PasswordBox">
              <Border x:Name="Box" Background="{(_highContrast ? "Transparent" : InkHex(0x14))}" BorderBrush="{(_highContrast ? Hex(SystemColors.WindowTextColor) : InkHex(0x33))}" BorderThickness="1" CornerRadius="8" Padding="10,0">
                <Grid>
                  <TextBlock x:Name="Hint" Text="{System.Security.SecurityElement.Escape(hint)}" Foreground="{Hex(_highContrast ? SystemColors.GrayTextColor : ((SolidColorBrush)PanelFill(1)).Color with { A = 0x80 })}" FontSize="12" VerticalAlignment="Center" IsHitTestVisible="False" />
                  <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="Center" Focusable="False" />
                </Grid>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsKeyboardFocusWithin" Value="True"><Setter TargetName="Box" Property="BorderBrush" Value="{Hex(AccentColor)}" /><Setter TargetName="Box" Property="BorderThickness" Value="1.5" /></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
        var box = new PasswordBox
        {
            Template = template, Height = 32, FontSize = 12, Foreground = QuickInk, CaretBrush = QuickInk, SelectionBrush = new SolidColorBrush(AccentColor),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(box, hint);
        // The hint shows only while the box is empty.
        box.PasswordChanged += (_, _) => { if (box.Template.FindName("Hint", box) is TextBlock h) h.Visibility = box.Password.Length > 0 ? Visibility.Collapsed : Visibility.Visible; };
        return box;
    }

    // Windows 11's rounder icons, the same code points as MDL2's, which draws them on Windows 10.
    private static readonly FontFamily QuickSymbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private static TextBlock QuickIcon(string glyph, double size, Brush ink) => new()
    {
        Text = glyph, FontFamily = QuickSymbols, FontSize = size, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    // Drawn on a 16 px square about its middle: the icon fonts' own Wi-Fi sits off centre.
    private FrameworkElement Drawn(double size, double width, Brush ink, params Path[] parts)
    {
        foreach (var part in parts) { if (part.Stroke is not null) part.Stroke = ink; if (part.Fill is not null) part.Fill = ink; }
        var box = Box(size, width, parts);
        box.HorizontalAlignment = HorizontalAlignment.Center;
        return box;
    }

    /// <summary>The Wi-Fi fan: a point and three arcs, the first <paramref name="bars"/> of the four lit; a secured network's has a lock over its corner, as Windows' own.</summary>
    private FrameworkElement WifiFan(double size, int bars, Brush ink, bool locked = false)
    {
        double Lit(int bar) => bars >= bar ? 1 : 0.3;
        Path[] fan =
        [
            Fill("M6.6,12.9 A1.4,1.4 0 1 1 9.4,12.9 A1.4,1.4 0 1 1 6.6,12.9 Z", Lit(1)),
            Stroke(Arc(8, 13, 4.3, -43, 43), Lit(2), 1.6), Stroke(Arc(8, 13, 7.5, -43, 43), Lit(3), 1.6), Stroke(Arc(8, 13, 10.7, -43, 43), Lit(4), 1.6),
        ];
        if (!locked) return Drawn(size, 16, ink, fan);
        // The fan is cut back round the lock, so the two read apart on any background.
        var room = Geometry.Combine(new RectangleGeometry(new Rect(-4, -4, 26, 26)), new RectangleGeometry(new Rect(9.6, 5.8, 10, 14), 2.6, 2.6), GeometryCombineMode.Exclude, null);
        foreach (var part in fan) part.Clip = room;
        return Drawn(size, 16, ink, [.. fan, Fill("M11.8,10.3 H16.4 A1,1 0 0 1 17.4,11.3 V14.9 A1,1 0 0 1 16.4,15.9 H11.8 A1,1 0 0 1 10.8,14.9 V11.3 A1,1 0 0 1 11.8,10.3 Z"),
            Stroke("M12.4,10.4 V8.8 A1.7,1.7 0 0 1 15.8,8.8 V10.4", 1, 1.2)]);
    }

    private FrameworkElement BluetoothRune(double size, Brush ink) =>
        Drawn(size, 16, ink, Stroke("M4.4,4.7 L11.6,11.3 L8,14.6 L8,1.4 L11.6,4.7 L4.4,11.3", 1, 1.5));

    // The two screens of a projection choice: filled where the picture shows.
    private FrameworkElement ScreensIcon(QuickSwitches.Projection to, Brush ink)
    {
        const string Left = "M1.7,4 H9.3 V12 H1.7 Z", Right = "M12.7,4 H20.3 V12 H12.7 Z";
        Path[] parts = to switch
        {
            QuickSwitches.Projection.Clone => [Stroke("M5,9.5 H2.7 V2.5 H13.3 V4.5", 1, 1.4), Fill("M8,7 H19.3 V14 H8 Z"), Stroke("M8,7 H19.3 V14 H8 Z", 1, 1.4)],
            QuickSwitches.Projection.Extend => [Fill(Left), Stroke(Left, 1, 1.4), Fill(Right), Stroke(Right, 1, 1.4)],
            QuickSwitches.Projection.External => [Stroke(Left, 0.6, 1.4), Fill(Right), Stroke(Right, 1, 1.4)],
            _ => [Fill(Left), Stroke(Left, 1, 1.4), Stroke(Right, 0.6, 1.4)],
        };
        return Drawn(15, 22, ink, parts);
    }

    /// <summary>A switch, drawn only: the button round it takes the click.</summary>
    // A tick box under a row, in line with its name.
    private Button QuickCheck(string text, bool on, Action flip)
    {
        var box = new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0),
            Background = on ? QuickAccent : Brushes.Transparent, BorderThickness = new Thickness(on ? 0 : 1.5), BorderBrush = PanelFill(0.5),
            Child = on ? QuickIcon("\uE73E", 11, IconOnAccent) : null,
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0), Children = { box, QuickText(text, 12.5) } };
        var check = QuickButton(row, text, () => { flip(); Panel.Swap(QuickSize(), QuickView(), quiet: true); }, pressed: on);
        check.Height = 34;
        check.HorizontalAlignment = HorizontalAlignment.Left;
        check.Margin = new Thickness(46, 4, 0, 10);
        return check;
    }

    private FrameworkElement QuickToggle(bool on) => new Border
    {
        Width = 38, Height = 22, CornerRadius = new CornerRadius(11), VerticalAlignment = VerticalAlignment.Center,
        Background = on ? QuickAccent : PanelFill(0.18), BorderThickness = new Thickness(_highContrast ? 1 : 0), BorderBrush = QuickInk,
        Child = new Border
        {
            Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = on ? IconOnAccent : QuickInk,
            HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(_highContrast ? 2 : 3, 0, _highContrast ? 2 : 3, 0),
        },
    };

    private ControlTemplate? _sliderTemplate;
    private Style? _sliderFocus;

    // The ring round a slider reached with the keyboard: WPF leaves it out after a click.
    private Style SliderFocus() => _sliderFocus ??= (Style)XamlReader.Parse($"""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Setter Property="Control.Template"><Setter.Value><ControlTemplate>
            <Border BorderThickness="1.5" CornerRadius="6" Margin="-4,-2" BorderBrush="{(_highContrast ? Hex(SystemColors.HighlightColor) : InkHex(0xFF))}" />
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """);

    // The theme's accent up to a white thumb, on a faint track of the bar's ink, so it reads on light and dark themes.
    private ControlTemplate SliderTemplate()
    {
        if (_sliderTemplate is not null) return _sliderTemplate;
        return _sliderTemplate = SliderTemplate(Hex(AccentColor), _highContrast ? Hex(SystemColors.GrayTextColor) : InkHex(0x2E));
    }

    /// <summary>A slider with a thin track, <paramref name="fill"/> up to the white knob and <paramref name="rest"/> past it.</summary>
    internal static ControlTemplate SliderTemplate(string fill, string rest)
    {
        string Side(string color, string corners) => $"""
            <RepeatButton Focusable="False" IsTabStop="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton">
              <Border Background="Transparent"><Border Height="5" CornerRadius="{corners}" Background="{color}" /></Border>
            </ControlTemplate></RepeatButton.Template></RepeatButton>
            """;
        return (ControlTemplate)XamlReader.Parse($"""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
              <Grid Background="Transparent" MinHeight="20">
                <Track x:Name="PART_Track">
                  <Track.DecreaseRepeatButton>{Side(fill, "2.5,0,0,2.5")}</Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb x:Name="Knob" Width="16" Height="16" Focusable="False"><Thumb.Template><ControlTemplate TargetType="Thumb">
                    <Grid><Ellipse Fill="White" Stroke="#30000000" StrokeThickness="1" /></Grid>
                  </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton>{Side(rest, "0,2.5,2.5,0")}</Track.IncreaseRepeatButton>
                </Track>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Knob" Property="Width" Value="18" /><Setter TargetName="Knob" Property="Height" Value="18" /></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
    }
}
