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
    private const string DockWarning = "#F5C400";

    private FrameworkElement DockOptionPreview(Enum option, string label)
    {
        var scene = new Grid { Width = 86, Height = 44, ClipToBounds = true };
        var strip = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (option is DockBarShape shape)
        {
            bool flush = shape == DockBarShape.Docked;
            scene.Children.Add(new Border
            {
                Height = 10, Width = flush ? 86 : shape == DockBarShape.Capsule ? 44 : 76,
                CornerRadius = new CornerRadius(flush ? 0 : 5), VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, flush ? 0 : 4), Child = strip,
                Background = shape == DockBarShape.Tiles ? Brushes.Transparent : UI.Brush("#323B4C")
            });
            for (int i = 0; i < 5; i++)
                strip.Children.Add(new Border { Width = 5, Height = 5, Margin = new Thickness(1), CornerRadius = new CornerRadius(1), Background = UI.Brush("#B0BED7") });
        }
        else if (option is DockIndicator marker)
        {
            strip.VerticalAlignment = VerticalAlignment.Center;
            scene.Children.Add(strip);
            foreach (var color in new[] { "#508BFF", "#AF76ED", "#3BCE97" })
            {
                var app = new StackPanel { Margin = new Thickness(3) };
                app.Children.Add(new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = UI.Brush(color) });
                double size = marker == DockIndicator.LargeDot ? 5 : 3;
                app.Children.Add(new Border { Width = marker == DockIndicator.Line ? 14 : size, Height = size,
                    Margin = new Thickness(0, 4, 0, 0), CornerRadius = new CornerRadius(3), Background = Brushes.White });
                strip.Children.Add(app);
            }
        }
        return new StackPanel { Children = {
            new Border { Child = scene, CornerRadius = new CornerRadius(6), Background = UI.Brush("#101520"), Margin = new Thickness(0, 0, 0, 6) },
            TextLine(label, 12, TextSecondary)
        } };
    }

    private void DockAppearance(DockReplacementSettings d)
    {
        var rows = new List<FrameworkElement>
        {
            Row(Loc.T("样式", "Style"), ActionButton(CurrentThemeName(), () => ShowPage(ThemePage)),
                DockCaption(Loc.T("适用于整个应用；在“面板主题”中更改。", "Applies to the whole app; change it under Panel theme."))),
            DockSegment(Loc.T("位置", "Position"), d.Edge, v => d.Edge = v,
                Loc.T("适用于每个显示器上的栏。岛会离开栏所在的边缘。开始菜单和 Windows 面板仍在 Windows 任务栏的边缘打开。",
                    "Applies to the bar on every monitor. The island moves off the bar's edge. Start and Windows' panels still open at the edge of Windows' taskbar."),
                e => e == DockEdge.Bottom ? Loc.T("底部", "Bottom") : Loc.T("顶部", "Top"), 130, 2),
            DockSegment(Loc.T("形状", "Shape"), d.Shape, v => d.Shape = v, null,
                s => s switch { DockBarShape.Docked => Loc.T("停靠", "Docked"), DockBarShape.Floating => Loc.T("浮动", "Floating"), DockBarShape.Capsule => Loc.T("胶囊", "Capsule"), _ => Loc.T("平铺", "Tiles") },
                280, 4, rebuild: true),
        };
        DockCard([rows[0]]);
        rows.RemoveAt(0);
        if (d.Shape != DockBarShape.Docked)
            rows.Add(DockSwitch(Loc.T("为栏保留空间", "Keep room for the bar"), d.KeepRoom, v => d.KeepRoom = v,
                Loc.T("最大化的窗口停在栏及其间隙上方，与停靠相同。不能与自动隐藏同时使用。", "Maximized windows end above the bar and its gap, as with Docked. Not with Auto-hide."), enabled: !d.AutoHide));
        rows.Add(DockSegment(Loc.T("打开应用标记", "Open app marker"), d.Indicator, v => d.Indicator = v, null,
            i => i switch { DockIndicator.LargeDot => Loc.T("大圆点", "Large dot"), DockIndicator.Line => Loc.T("线", "Line"), _ => Loc.T("圆点", "Dot") }, 210, 3));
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
        DockGeneralSection(Loc.T("栏布局", "Bar layout"), "", rows, twoColumns: false);
        CardFrame(Loc.T("开始图标", "Start icon"), "", null, null, body: true).Children.Add(DockStartIcons(d));
        rows.Clear();
        rows.Add(DockSliderRow(Loc.T("高度", "Height"), null, d.Height, DockReplacementLayout.MinHeight, DockReplacementLayout.MaxHeight, 2, " px", v => d.Height = v));
        rows.Add(DockSliderRow(Loc.T("图标大小", "Icon size"), null, d.IconSize, DockReplacementLayout.MinIconSize, DockReplacementLayout.MaxIconSize, 2, " px", v => d.IconSize = v));
        rows.Add(DockSliderRow(Loc.T("小组件大小", "Widget size"), null, d.WidgetScale, DockReplacementLayout.MinWidgetScale, DockReplacementLayout.MaxWidgetScale, 5, " %", v => d.WidgetScale = v));
        DockGeneralSection(Loc.T("大小", "Size"), "", rows);
        rows.Clear();
        rows.Add(DockSegment(Loc.T("背景", "Background"), d.Background, v => d.Background = v,
            Loc.T("岛：与收起的岛相同。主题：主题的背景色。", "Island: like the closed island. Theme: the theme's background colour."),
            b => b == DockBarBackground.Island ? Loc.T("岛", "Island") : Loc.T("主题", "Theme"), 130, 2));
        rows.Add(DockSliderRow(Loc.T("透明度", "Transparency"), null, d.Transparency, 0, 100, 1, " %", v => d.Transparency = v));
        rows.Add(DockGlassRow(d));
        if (d.Glass == DockBarGlass.LiquidGlassPlus)
        {
            rows.Add(DockSwitch(Loc.T("岛的工具栏也使用", "The island's tool bar too"), d.GlassOnIslandToolbar, v => d.GlassOnIslandToolbar = v,
                Loc.T("岛的 Glass 开启时，展开的岛的工具栏也使用 Liquid Glass +，没有弹跳效果；此时岛展开时不会出现在截图、录屏和屏幕共享中。",
                    "The open island's tool bar takes Liquid Glass + too, without the bouncy drop, when the island's Glass is on; while the island is then open, it is left out of screenshots, recordings and screen sharing.")));
        }
        if (d.Glass != DockBarGlass.Off)
        {
            rows.Add(Row(Loc.T("折射、磨砂和边缘高光也适用于岛", "Refraction, Frost and Rim light also apply to the island"), new TextBlock()));
            rows.Add(DockSliderRow(Loc.T("折射", "Refraction"), Loc.T("边缘弯折后面内容的强度", "How strongly the edge bends what is behind"), d.GlassRefraction, 0, 200, 1, " %", v => d.GlassRefraction = v));
            rows.Add(DockSliderRow(Loc.T("磨砂", "Frost"), Loc.T("中间背景的模糊程度", "How much the background blurs in the middle"), d.GlassFrost, 0, 200, 1, " %", v => d.GlassFrost = v));
            rows.Add(DockSliderRow(Loc.T("边缘高光", "Rim light"), Loc.T("玻璃边缘的亮度", "How brightly the glass's edge shines"), d.GlassRim, 0, 200, 1, " %", v => d.GlassRim = v));
            rows.Add(DockSliderRow(Loc.T("每秒帧数", "Frames per second"), Loc.T("也适用于岛", "Applies to the island too"), d.GlassFps, 10, 30, 5, "", v => d.GlassFps = v,
                Loc.T("数值越高越耗电", "A higher value uses more battery")));
        }
        rows.Add(Row(Loc.T("颜色和主题也适用于任务栏", "Colours and theme apply to the taskbar too"), ActionButton(Loc.T("主题", "Themes"), () => ShowPage(ThemePage))));
        DockGeneralSection(Loc.T("背景与玻璃", "Background and glass"), "", rows, twoColumns: false);
    }

    private string CurrentThemeName()
    {
        try { return PanelThemes.Find(PanelThemes.NormalizeId(S.PanelTheme), true, PanelTheme.UserThemes).DisplayName; }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { return Loc.T("主题", "Themes"); }
    }

    // Glass: its three choices beside the description, the notes on Liquid Glass +, recordings and battery under it, as Crest's.
    private FrameworkElement DockGlassRow(DockReplacementSettings d)
    {
        var row = (Grid)DockSegment(Loc.T("玻璃", "Glass"), d.Glass, v => d.Glass = v,
            Loc.T("实时显示栏后面的内容，每秒最多 30 次。开启时，栏不会出现在截图、录屏和屏幕共享中。",
                "Shows what is behind the taskbar, live, up to 30 times a second. While it is on, the taskbar is left out of screenshots, recordings and screen sharing."),
            g => g switch { DockBarGlass.Off => Loc.T("关", "Off"), DockBarGlass.Glass => Loc.T("玻璃", "Glass"), _ => "Liquid Glass +" }, 360, 3, rebuild: true);
        var labels = row.Children.OfType<StackPanel>().First();
        foreach (var note in new[]
        {
            Loc.T("使用 Liquid Glass + 时，栏的内容始终为白色，背景设置不再适用。", "With Liquid Glass + the taskbar's content is always white, and Background does not apply."),
            Loc.T("DeckIsland 不出现在录屏中时，NVIDIA 即时重放会关闭，直到你在 NVIDIA 应用中重新开启。",
                "NVIDIA's Instant Replay switches off as soon as DeckIsland keeps out of recordings, and stays off until you switch it on again in the NVIDIA app."),
        })
        {
            var line = DockCaption(note); line.Margin = new Thickness(0, 4, 0, 0);
            labels.Children.Add(line);
        }
        labels.Children.Add(DockWarningLine(Loc.T("更耗电：每次屏幕变化时 Windows 都要做更多工作", "Uses more battery: Windows does more work every time the screen changes")));
        return row;
    }

    private StackPanel DockWarningLine(string text)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        line.Children.Add(new TextBlock { Text = "", FontFamily = DockSymbols, FontSize = 11, Foreground = UI.Brush(DockWarning), Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Top });
        var words = TextLine(text, 11.5, DockWarning); words.TextWrapping = TextWrapping.Wrap;
        line.Children.Add(words);
        return line;
    }

    // A slider with its value at the right, the name and an optional description and warning at the left.
    private Grid DockSliderRow(string title, string? description, int value, int min, int max, int step, string unit, Action<int> set, string? warning = null)
    {
        var row = new Grid { MinHeight = 44 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, description is null ? 0 : 8, 12, description is null ? 0 : 8) };
        labels.Children.Add(TextLine(title, 13, TextPrimary));
        if (description is not null) labels.Children.Add(DockCaption(description));
        if (warning is not null) labels.Children.Add(DockWarningLine(warning));
        row.Children.Add(labels);

        var slider = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        slider.SetResourceReference(StyleProperty, "SettingsSlider");
        AutomationProperties.SetName(slider, title);
        Grid.SetColumn(slider, 1);
        row.Children.Add(slider);
        var number = TextLine(value + unit, 12, TextSecondary);
        number.HorizontalAlignment = HorizontalAlignment.Right; number.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(number, 2);
        row.Children.Add(number);
        slider.ValueChanged += (_, e) =>
        {
            int next = (int)e.NewValue;
            number.Text = next + unit;
            DockEdit(_ => set(next));
        };
        return row;
    }

    // Start icon: a tile per icon, three to a row, each with its mark on a little bar and its name under it.
    private FrameworkElement DockStartIcons(DockReplacementSettings d)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 12) };
        var tiles = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 0, -4, 0) };
        tiles.SizeChanged += (_, e) => tiles.Columns = e.NewSize.Width >= 660 ? 6 : 3;
        var ink = UI.Brush(TextPrimary);
        foreach (var icon in Enum.GetValues<DockStartIcon>())
        {
            string name = icon == DockStartIcon.DeckIsland ? "DeckIsland" : icon switch
            {
                DockStartIcon.Windows => "Windows", DockStartIcon.Dots => Loc.T("圆点", "Dots"), DockStartIcon.Rocket => Loc.T("火箭", "Rocket"),
                DockStartIcon.Sparkle => Loc.T("闪光", "Sparkle"), _ => Loc.T("星星", "Star"),
            };
            var bar = new Border { Width = 72, Height = 42, CornerRadius = new CornerRadius(6), Background = UI.Brush(_palette.Dark ? "#101014" : _palette.RowDivider), Child = DockReplacementBar.StartMark(icon, 20, ink) };
            var label = TextLine(name, 12, TextSecondary); label.HorizontalAlignment = HorizontalAlignment.Center; label.Margin = new Thickness(0, 6, 0, 0);
            var tile = new RadioButton
            {
                Style = (Style)FindResource("SettingsTile"), GroupName = "DockStartIcon", IsChecked = d.StartIcon == icon, Margin = new Thickness(4),
                Content = new StackPanel { Children = { bar, label } },
            };
            AutomationProperties.SetName(tile, name);
            tile.Checked += (_, _) => DockEdit(s => s.StartIcon = icon);
            tiles.Children.Add(tile);
        }
        panel.Children.Add(tiles);
        return panel;
    }
}
