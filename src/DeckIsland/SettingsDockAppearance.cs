using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// Settings → Dock → Appearance, after Crest's taskbar Appearance page: the style, position, shape, room, marker, magnification, the
// Start icon's tiles, sizes, background, transparency, glass and its look, and the way to Themes.
public sealed partial class SettingsWindow
{
    // The bar's own colors in its pictures, the same in both themes as the bar itself is dark.
    private const string DockPictureScene = "#152033", DockPictureBar = "#08080A", DockPictureInk = "#D5D9E2";

    private static StackPanel DockPictureDots(string first = DockPictureInk)
    {
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 3; i++)
            dots.Children.Add(new Border { Width = 6, Height = 6, Margin = new Thickness(2, 0, 2, 0), CornerRadius = new CornerRadius(1.5), Background = UI.Brush(i == 0 ? first : DockPictureInk) });
        return dots;
    }

    // The picture covers its card's stage, over the stage's own padding.
    private static Border DockPicture(double width, Brush ground, UIElement content) => new()
    { Width = width - 20, Height = 66, Margin = new Thickness(-10, 0, -10, 0), CornerRadius = new CornerRadius(8), Background = ground, Child = content, ClipToBounds = true };

    private static FrameworkElement DockShapePicture(DockBarShape shape, double width)
    {
        Border Bar(double size, double corner) => new()
        { Width = size, Height = 18, Margin = new Thickness(3, 0, 3, 0), CornerRadius = new CornerRadius(corner), Background = UI.Brush(DockPictureBar), Child = DockPictureDots("#7FB0FF") };
        var bars = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, shape == DockBarShape.Docked ? 0 : 8) };
        foreach (var (size, corner) in shape switch
        {
            DockBarShape.Docked => new[] { (width - 20, 0d) },
            DockBarShape.Floating => [(width - 42, 5d)],
            DockBarShape.Capsule => [(112d, 9d)],
            _ => [(38d, 5d), (70d, 5d), (38d, 5d)]
        }) bars.Children.Add(Bar(size, corner));
        if (shape == DockBarShape.Docked) ((Border)bars.Children[0]).CornerRadius = new CornerRadius(0, 0, 8, 8);
        return DockPicture(width, UI.Brush(DockPictureScene), bars);
    }

    // Three apps, the first two open.
    private static FrameworkElement DockMarkerPicture(DockIndicator marker)
    {
        var apps = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (color, open) in new[] { ("#4C8DFF", true), ("#F58CC4", true), ("#6EE79A", false) })
        {
            var (wide, high) = marker switch { DockIndicator.Line => (16d, 3d), DockIndicator.LargeDot => (7d, 7d), _ => (4d, 4d) };
            apps.Children.Add(new StackPanel
            {
                Margin = new Thickness(9, 6, 9, 0),
                Children =
                {
                    new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(7), Background = UI.Brush(color) },
                    new Border { Width = wide, Height = high, Margin = new Thickness(0, 5, 0, 7 - high), CornerRadius = new CornerRadius(high / 2), Background = open ? Brushes.White : Brushes.Transparent }
                }
            });
        }
        return apps;
    }

    private static FrameworkElement DockGlassPicture(DockBarGlass glass, double width)
    {
        var ground = new LinearGradientBrush([new(Color.FromRgb(0x2F, 0x4F, 0x9B), 0), new(Color.FromRgb(0x6D, 0x3F, 0x9A), .55), new(Color.FromRgb(0xC0, 0x5C, 0x7E), 1)], new Point(0, 0), new Point(1, 1));
        return DockPicture(width, ground, new Border
        {
            Height = 20, Margin = new Thickness(8, 0, 8, 8), VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(5), Child = DockPictureDots(),
            Background = glass switch { DockBarGlass.Off => UI.Brush(DockPictureBar), DockBarGlass.Glass => UI.Brush("#80201830"), _ => UI.Brush("#4DFFFFFF") },
            BorderBrush = UI.Brush("#B3FFFFFF"), BorderThickness = new Thickness(glass == DockBarGlass.LiquidGlassPlus ? 1 : 0)
        });
    }

    // The theme the bar takes, in the page's header, with the way to change it.
    private Border DockStylePill()
    {
        var label = TextLine(Loc.T("样式", "Style"), 13, TextSecondary); label.VerticalAlignment = VerticalAlignment.Center;
        var name = TextLine(CurrentThemeName(), 13, TextPrimary, FontWeights.SemiBold); name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(10, 0, 10, 0);
        return new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 4, 12, 4), Background = UI.Brush(_palette.Card), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1),
            ToolTip = Loc.T("适用于整个应用；在“面板主题”中更改。", "Applies to the whole app; change it under Panel theme."),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { label, name, PageLink(Loc.T("面板主题", "Panel theme"), ThemePage) } }
        };
    }

    private void DockAppearance(DockReplacementSettings d)
    {
        const double card = 214;
        var position = DockSegment(Loc.T("位置", "Position"), d.Edge, v => d.Edge = v,
            Loc.T("适用于每个显示器上的栏。岛会离开栏所在的边缘。开始菜单和 Windows 面板仍在 Windows 任务栏的边缘打开。",
                "Applies to the bar on every monitor. The island moves off the bar's edge. Start and Windows' panels still open at the edge of Windows' taskbar."),
            e => e == DockEdge.Bottom ? Loc.T("底部", "Bottom") : Loc.T("顶部", "Top"), 170, 2);
        position.Tag = NoDivider;
        string shapes = Loc.T("形状", "Shape"), markers = Loc.T("打开应用标记", "Open app marker"), glasses = Loc.T("玻璃", "Glass");
        var shapeCaption = Caption(shapes); shapeCaption.Margin = new Thickness(0, 16, 0, 8);
        var rows = new List<FrameworkElement>
        {
            position, shapeCaption,
            PictureChoices(shapes, Enum.GetValues<DockBarShape>(), d.Shape,
                s => s switch { DockBarShape.Docked => Loc.T("停靠", "Docked"), DockBarShape.Floating => Loc.T("浮动", "Floating"), DockBarShape.Capsule => Loc.T("胶囊", "Capsule"), _ => Loc.T("平铺", "Tiles") },
                s => DockShapePicture(s, card), card, v => DockEdit(s => s.Shape = v, rebuild: true)),
            Caption(markers),
            PictureChoices(markers, Enum.GetValues<DockIndicator>(), d.Indicator,
                i => i switch { DockIndicator.LargeDot => Loc.T("大圆点", "Large dot"), DockIndicator.Line => Loc.T("线", "Line"), _ => Loc.T("圆点", "Dot") },
                DockMarkerPicture, card, v => DockEdit(s => s.Indicator = v)),
            FooterRule(),
        };
        if (d.Shape != DockBarShape.Docked)
            rows.Add(DockSwitch(Loc.T("为栏保留空间", "Keep room for the bar"), d.KeepRoom, v => d.KeepRoom = v,
                Loc.T("最大化的窗口停在栏及其间隙上方，与停靠相同。不能与自动隐藏同时使用。", "Maximized windows end above the bar and its gap, as with Docked. Not with Auto-hide."), enabled: !d.AutoHide));
        rows.Add(DockSwitch(Loc.T("指针下的图标放大", "Magnify icons under the pointer"), d.Magnification, v => d.Magnification = v,
            Loc.T("关闭后，图标只会轻微抬起，与系统关闭动画时一样。", "When off, the icons only lift a little, as when the system turns animations off."), rebuild: true));
        if (d.Magnification)
        {
            rows.Add(DockSliderRow(Loc.T("放大大小", "Magnify size"), Loc.T("指针下图标的大小。", "How big the icon under the pointer grows."),
                d.MagnifySize, DockReplacementMotion.MinMagnifySize, DockReplacementMotion.MaxMagnifySize, 10, " %", v => d.MagnifySize = v));
            rows.Add(DockSliderRow(Loc.T("放大范围", "Magnify reach"), Loc.T("每侧随之放大的图标数。", "How many icons on each side grow with it."),
                d.MagnifyReach, DockReplacementMotion.MinMagnifyReach, DockReplacementMotion.MaxMagnifyReach, 1, "", v => d.MagnifyReach = v));
            rows.Add(DockSegment(Loc.T("放大手感", "Magnify feel"), d.MagnifyFeel, v => d.MagnifyFeel = v,
                Loc.T("灵敏：与 Crest 相同。平滑：较慢，无回弹。弹性：明显回弹。", "Snappy: as Crest. Smooth: slower, no bounce. Bouncy: a visible overshoot."),
                f => f switch { DockMagnifyFeel.Smooth => Loc.T("平滑", "Smooth"), DockMagnifyFeel.Bouncy => Loc.T("弹性", "Bouncy"), _ => Loc.T("灵敏", "Snappy") }, 240, 3));
        }
        DockGeneralSection(Loc.T("栏布局", "Bar layout"), Loc.T("栏的位置、形状以及如何标记打开的应用。", "Where the bar sits, its shape and how open apps are marked."), rows);
        DockGeneralSection(Loc.T("开始图标", "Start icon"), Loc.T("栏开头的按钮。", "The button at the start of the bar."), [DockStartIcons(d)]);
        DockGeneralSection(Loc.T("大小", "Size"), Loc.T("栏的高度以及其中内容的大小。", "How tall the bar is and how big its contents are."),
        [
            DockSliderRow(Loc.T("高度", "Height"), null, d.Height, DockReplacementLayout.MinHeight, DockReplacementLayout.MaxHeight, 2, " px", v => d.Height = v),
            DockSliderRow(Loc.T("图标大小", "Icon size"), null, d.IconSize, DockReplacementLayout.MinIconSize, DockReplacementLayout.MaxIconSize, 2, " px", v => d.IconSize = v),
            DockSliderRow(Loc.T("小组件大小", "Widget size"), null, d.WidgetScale, DockReplacementLayout.MinWidgetScale, DockReplacementLayout.MaxWidgetScale, 5, " %", v => d.WidgetScale = v),
            DockSliderRow(Loc.T("组件间距", "Spacing between widgets"), null, d.WidgetSpacing, DockReplacementLayout.MinWidgetSpacing, DockReplacementLayout.MaxWidgetSpacing, 1, " px", v => d.WidgetSpacing = v),
        ]);
        rows =
        [
            DockSegment(Loc.T("背景", "Background"), d.Background, v => d.Background = v,
                Loc.T("岛：与收起的岛相同。主题：主题的背景色。", "Island: like the closed island. Theme: the theme's background colour."),
                b => b == DockBarBackground.Island ? Loc.T("岛", "Island") : Loc.T("主题", "Theme"), 150, 2),
            DockSliderRow(Loc.T("透明度", "Transparency"), null, d.Transparency, 0, 100, 1, " %", v => d.Transparency = v),
            FooterRule(), DockGlassRow(d, glasses),
        ];
        if (d.Glass == DockBarGlass.LiquidGlassPlus)
            rows.Add(DockSwitch(Loc.T("岛的工具栏也使用", "The island's tool bar too"), d.GlassOnIslandToolbar, v => d.GlassOnIslandToolbar = v,
                Loc.T("岛的 Glass 开启时，展开的岛的工具栏也使用 Liquid Glass +，没有弹跳效果；此时岛展开时不会出现在截图、录屏和屏幕共享中。",
                    "The open island's tool bar takes Liquid Glass + too, without the bouncy drop, when the island's Glass is on; while the island is then open, it is left out of screenshots, recordings and screen sharing.")));
        if (d.Glass != DockBarGlass.Off)
        {
            rows.Add(CardNote(Loc.T("折射、磨砂和边缘高光也适用于岛", "Refraction, Frost and Rim light also apply to the island")));
            rows.Add(DockSliderRow(Loc.T("折射", "Refraction"), Loc.T("边缘弯折后面内容的强度", "How strongly the edge bends what is behind"), d.GlassRefraction, 0, 200, 1, " %", v => d.GlassRefraction = v));
            rows.Add(DockSliderRow(Loc.T("磨砂", "Frost"), Loc.T("中间背景的模糊程度", "How much the background blurs in the middle"), d.GlassFrost, 0, 200, 1, " %", v => d.GlassFrost = v));
            rows.Add(DockSliderRow(Loc.T("边缘高光", "Rim light"), Loc.T("玻璃边缘的亮度", "How brightly the glass's edge shines"), d.GlassRim, 0, 200, 1, " %", v => d.GlassRim = v));
            rows.Add(DockSliderRow(Loc.T("每秒帧数", "Frames per second"), Loc.T("也适用于岛", "Applies to the island too"), d.GlassFps, 10, 30, 5, "", v => d.GlassFps = v,
                Loc.T("数值越高越耗电", "A higher value uses more battery")));
        }
        DockGeneralSection(Loc.T("背景与玻璃", "Background and glass"), Loc.T("栏的填充、透明度和实时玻璃效果。", "The bar's fill, see-through level and live glass effect."), rows);
    }

    private string CurrentThemeName()
    {
        try { return PanelThemes.Find(PanelThemes.NormalizeId(S.PanelTheme), true, PanelTheme.UserThemes).DisplayName; }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { return Loc.T("主题", "Themes"); }
    }

    // Glass: its three choices as pictures beside the description, or under it where the card is narrow, with the notes on
    // Liquid Glass +, recordings and battery.
    private DockPanel DockGlassRow(DockReplacementSettings d, string title)
    {
        const double card = 183;
        var words = new StackPanel { Children = { TextLine(title, 14, TextPrimary, FontWeights.SemiBold) } };
        foreach (var note in new[]
        {
            Loc.T("实时显示栏后面的内容，每秒最多 30 次。开启时，栏不会出现在截图、录屏和屏幕共享中。",
                "Shows what is behind the taskbar, live, up to 30 times a second. While it is on, the taskbar is left out of screenshots, recordings and screen sharing."),
            Loc.T("使用 Liquid Glass + 时，栏的内容始终为白色，背景设置不再适用。", "With Liquid Glass + the taskbar's content is always white, and Background does not apply."),
            Loc.T("DeckIsland 不出现在录屏中时，NVIDIA 即时重放会关闭，直到你在 NVIDIA 应用中重新开启。",
                "NVIDIA's Instant Replay switches off as soon as DeckIsland keeps out of recordings, and stays off until you switch it on again in the NVIDIA app."),
        })
        {
            var line = TextLine(note, 12.5, TextSecondary); line.TextWrapping = TextWrapping.Wrap; line.Margin = new Thickness(0, 4, 0, 5);
            words.Children.Add(line);
        }
        words.Children.Add(StatusBox(BoxTone.Caution, Loc.T("更耗电：每次屏幕变化时 Windows 都要做更多工作", "Uses more battery: Windows does more work every time the screen changes"), ""));
        var cards = PictureChoices(title, Enum.GetValues<DockBarGlass>(), d.Glass,
            g => g switch { DockBarGlass.Off => Loc.T("关", "Off"), DockBarGlass.Glass => Loc.T("玻璃", "Glass"), _ => "Liquid Glass +" },
            g => DockGlassPicture(g, card), card, v => DockEdit(s => s.Glass = v, rebuild: true));
        var row = new DockPanel { Tag = NoDivider, Children = { cards, words } };
        void Fit(double width)
        {
            bool beside = width >= 3 * (card + 12) + 360;
            DockPanel.SetDock(cards, beside ? Dock.Right : Dock.Bottom);
            words.Margin = new Thickness(0, 0, beside ? 24 : 0, 0);
            cards.Margin = new Thickness(0, beside ? 0 : 8, -12, 0);
        }
        Fit(0);
        row.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(e.NewSize.Width); };
        return row;
    }

    private DockPanel DockWarningLine(string text)
    {
        var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var icon = LineIcon(WarnIcon, 13, CautionColor); icon.Margin = new Thickness(0, 1, 8, 0); icon.VerticalAlignment = VerticalAlignment.Top;
        var words = TextLine(text, 12, CautionColor); words.TextWrapping = TextWrapping.Wrap;
        line.Children.Add(icon); line.Children.Add(words);
        return line;
    }

    // A slider under its name and value, with its ends named below it.
    private StackPanel DockSliderRow(string title, string? description, int value, int min, int max, int step, string unit, Action<int> set, string? warning = null)
    {
        var number = TextLine(value + unit, 12.5, TextPrimary, FontWeights.SemiBold);
        var pill = new Border { Child = number, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 3), Background = UI.Brush(_palette.Dark ? "#26262D" : "#E8EAF1") };
        var head = new DockPanel(); DockPanel.SetDock(pill, Dock.Right);
        head.Children.Add(pill); head.Children.Add(SettingLabel(title));
        var row = new StackPanel { Tag = HalfTile, Children = { head } };
        if (description is not null) row.Children.Add(Description(description));
        if (warning is not null) row.Children.Add(DockWarningLine(warning));

        var slider = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, Margin = new Thickness(0, 8, 0, 4) };
        slider.SetResourceReference(StyleProperty, "SettingsSlider");
        AutomationProperties.SetName(slider, title);
        if (description is not null) AutomationProperties.SetHelpText(slider, description);
        slider.ValueChanged += (_, e) =>
        {
            int next = (int)e.NewValue;
            number.Text = next + unit;
            DockEdit(_ => set(next));
        };
        row.Children.Add(slider);
        var most = TextLine(max + unit, 11.5, TextTertiary); DockPanel.SetDock(most, Dock.Right);
        row.Children.Add(new DockPanel { Children = { most, TextLine(min + unit, 11.5, TextTertiary) } });
        return row;
    }

    // Start icon: a card per icon with its mark.
    private WrapPanel DockStartIcons(DockReplacementSettings d) => PictureChoices(Loc.T("开始图标", "Start icon"), Enum.GetValues<DockStartIcon>(), d.StartIcon,
        icon => icon switch
        {
            DockStartIcon.DeckIsland => "DeckIsland", DockStartIcon.Windows => "Windows", DockStartIcon.Dots => Loc.T("圆点", "Dots"), DockStartIcon.Rocket => Loc.T("火箭", "Rocket"),
            DockStartIcon.Sparkle => Loc.T("闪光", "Sparkle"), _ => Loc.T("星星", "Star"),
        },
        icon => new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = UI.Brush("#222228"), Child = DockReplacementBar.StartMark(icon, 20, Brushes.White) },
        176, icon => DockEdit(s => s.StartIcon = icon));
}
