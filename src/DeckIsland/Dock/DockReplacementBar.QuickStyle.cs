using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace DeckIsland;

// The Quick Settings panel's own controls, after Crest's: a pill button (a quiet fill, or the accent for the action a row asks for)
// and the password field, a dark rounded box whose edge takes the accent while it has the keyboard. Drawn from templates so their
// hover, press, focus and disabled states come with them.
internal sealed partial class DockReplacementBar
{
    private static string Hex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
    private string InkHex(byte alpha) => Hex(((SolidColorBrush)_ink).Color with { A = alpha });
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
            Content = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = primary && !_highContrast ? Brushes.White : QuickInk },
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
                  <TextBlock x:Name="Hint" Text="{System.Security.SecurityElement.Escape(hint)}" Foreground="{Hex(_highContrast ? SystemColors.GrayTextColor : ((SolidColorBrush)MediaFill(1)).Color with { A = 0x80 })}" FontSize="12" VerticalAlignment="Center" IsHitTestVisible="False" />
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
}
