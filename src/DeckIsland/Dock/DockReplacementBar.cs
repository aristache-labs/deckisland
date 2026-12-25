using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeckIsland.Core;

namespace DeckIsland;

internal sealed partial class DockReplacementBar : Border
{
    private static readonly FontFamily Symbols = new("Segoe MDL2 Assets");
    private readonly int _icon;
    private readonly double _widgetFactor;
    private readonly bool _tiles;
    // The bar on the main screen draws every item; the others leave out widgets, tools and main-only Windows buttons.
    private readonly bool _primary;
    private readonly DockReplacementSettings _settings;
    private readonly Grid _desktop;
    private readonly DockPreviewScene _scene;
    private readonly bool _highContrast;
    private readonly bool _transparencyAllowed;
    private readonly DockBarGlass _glass;
    private readonly Brush _ink;
    private readonly Color _tint;

    // `edit`, when given, lets the items be dragged along the bar and onto the trash; it receives the new zones (DockReplacementBar.Drag).
    public DockReplacementBar(DockReplacementSettings settings, Grid desktop, DockPreviewScene scene, bool highContrast, Action<DockZones>? edit = null,
        DockFit? was = null, int apps = 3, bool primary = true, IReadOnlyList<DockBarApp>? realApps = null, IReadOnlyList<DockBarApp>? perWindow = null, DockBarTray? tray = null,
        DockStatusState? status = null)
    {
        _tray = tray;
        _status = status;
        _realApps = realApps;
        _perWindow = perWindow;
        if (realApps is not null) apps = realApps.Count;
        _primary = primary;
        WatchEmptySpace();
        // A bar with widgets of its own is not rearranged by dragging: its layout is put together from two lists (Settings, Dock).
        var forBar = settings.ForBar(primary);
        _edit = ReferenceEquals(forBar, settings) ? edit : null;
        _settings = settings = forBar;
        _desktop = desktop;
        _scene = scene;
        _highContrast = highContrast || SystemParameters.HighContrast;
        _transparencyAllowed = !_highContrast && PanelTheme.GlassAvailable;
        _glass = DockReplacementAppearance.EffectiveGlass(settings.Glass, _transparencyAllowed, RenderCapability.Tier >> 16 >= 2);
        _tint = _highContrast ? SystemColors.WindowColor
            : settings.Background == DockBarBackground.Island ? Colors.Black
            : PanelTheme.ColorOf("surface");
        _ink = _highContrast ? SystemColors.WindowTextBrush
            : settings.Background == DockBarBackground.Island ? Brushes.White
            : new SolidColorBrush(PanelTheme.ColorOf("textPrimary"));
        _icon = DockReplacementLayout.FitIcon(settings.Height, settings.IconSize);
        _widgetFactor = DockReplacementLayout.WidgetFactor(settings.Height, settings.IconSize, (int)Math.Round(settings.WidgetScale * TextScale.Factor));
        _tiles = settings.Shape == DockBarShape.Tiles;
        Height = settings.Height;
        double radius = _glass == DockBarGlass.LiquidGlassPlus && settings.Shape != DockBarShape.Docked
            ? Height / 2 : DockReplacementLayout.CornerRadius(settings.Shape, settings.Height);
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        FlowDirection = FlowDirection.LeftToRight;
        ClipSides(this);
        bool top = settings.Edge == DockEdge.Top;
        int sideGap = DockReplacementLayout.SideGap(settings.Shape);
        int edgeGap = DockReplacementLayout.EdgeGap(settings.Shape);
        _appCount = apps;
        _fit = FitBar(settings, desktop.ActualWidth, sideGap, was);
        Margin = new Thickness(sideGap, top ? edgeGap : 0, sideGap, top ? 0 : edgeGap);
        VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        ToolTip = _glass != settings.Glass
            ? _glass == DockBarGlass.Off ? Loc.T("透明效果不可用时，玻璃关闭。", "Glass is off while transparency effects are unavailable.") : Loc.T("此设备使用标准玻璃。", "Using standard glass on this device.")
            : null;
        if (settings.Shape == DockBarShape.Capsule)
        {
            HorizontalAlignment = HorizontalAlignment.Center;
            var zone = Zone(Shown(settings.Zones.Left.Concat(settings.Zones.Center).Concat(settings.Zones.Right)));
            zone.Margin = new Thickness(DockReplacementLayout.BarPadding, 0, DockReplacementLayout.BarPadding, 0);
            Child = Surface(zone, radius);
            return;
        }

        bool docked = settings.Shape == DockBarShape.Docked;
        var row = new ZonePanel(_tiles ? settings.WidgetSpacing : 0);
        ClipSides(row);
        if (!docked) row.Margin = new Thickness(DockReplacementLayout.BarPadding, 0, DockReplacementLayout.BarPadding, 0);
        row.Children.Add(Zone(Shown(settings.Zones.Left), padFirst: docked));
        row.Children.Add(Zone(Shown(settings.Zones.Center)));
        row.Children.Add(Zone(Shown(settings.Zones.Right), padLast: docked));
        Child = _tiles ? row : Surface(row, radius);
    }

    // Clipped at the sides only: a magnified icon grows past the bar's edge, as Crest's.
    private static void ClipSides(FrameworkElement element) =>
        element.SizeChanged += (_, e) => element.Clip = new RectangleGeometry(new Rect(0, -MagnifyRoom, e.NewSize.Width, e.NewSize.Height + 2 * MagnifyRoom));

    private const double MagnifyRoom = 200;

    private Grid Surface(FrameworkElement content, double radius)
    {
        var host = new Grid();
        var surface = new DockReplacementSurface(_settings, _desktop, _scene, _glass, _transparencyAllowed, _tint, radius);
        if (_scene.Live)
        {
            surface.Loaded += (_, _) => _scene.Changed += surface.InvalidateVisual;
            surface.Unloaded += (_, _) => _scene.Changed -= surface.InvalidateVisual;
        }
        host.Children.Add(surface);
        host.Children.Add(content);
        return host;
    }

    private StackPanel Zone(IEnumerable<string> ids, bool padFirst = false, bool padLast = false)
    {
        var zone = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var drawn = ids.Select(id => (Id: id, Item: (FrameworkElement?)Made(id))).ToArray();
        for (int i = 0; i < drawn.Length; i++)
        {
            FrameworkElement item = drawn[i].Item!;

            // In Docked, the outer items extend their hit targets into what would be bar padding.
            int left = padFirst && i == 0 ? DockReplacementLayout.BarPadding : 0;
            int right = padLast && i == drawn.Length - 1 ? DockReplacementLayout.BarPadding : 0;
            if (left + right > 0) item = new Border
            {
                Height = Height,
                Padding = new Thickness(left, 0, right, 0),
                Background = Brushes.Transparent,
                Child = item,
            };
            if (zone.Children.Count > 0) item.Margin = new Thickness(_settings.WidgetSpacing, 0, 0, 0);
            zone.Children.Add(item);
            Place(drawn[i].Id, item);
        }
        return zone;
    }

    private FrameworkElement? SampleItem(string id) => id switch
    {
        "start" => Slot("Windows Start", StartMark(), plate: true),
        "apps" => SampleApps(),
        _ when Application.Current is not App && DockReplacementItems.Widgets.Contains(id) =>
            Pill(DockItemInfo.Name(id), SampleFace(id, Variant(id), quotaSettings: _settings) ?? Glyph(DockItemInfo.Glyph(id), _icon * .75)),
        "weather" => WeatherItem(),
        "tray" => TrayItem(),
        "status" => StatusItem(),
        "clock" => ClockItem(),
        "deckisland" => Slot("DeckIsland menu", Text("D", _icon * 0.75)),
        "sys:searchbox" => SearchBox(),
        _ when IsHardware(id) => HardwareItem(id),
        _ when IsMedia(id) => MediaItem(id),
        _ when IsTime(id) => TimeWidget(id),
        _ when IsProductivity(id) => ProductivityWidget(id),
        _ when IsActivity(id) => ActivityWidget(id),
        "github" => GithubItem(),
        "currency" => CurrencyItem(),
        _ when id.StartsWith(DockReplacementItems.WindowsPrefix, StringComparison.Ordinal) => WindowsButton(id[DockReplacementItems.WindowsPrefix.Length..]),
        // Every other widget, tool and Windows button: its icon, until its own face comes with its step.
        _ => Slot(DockItemInfo.Name(id), Glyph(DockItemInfo.Glyph(id), _icon * 0.75)),
    };

    private FrameworkElement StartMark() => StartMark(_settings.StartIcon, _icon, _ink);

    // The Start button's icon at `size`; Settings → Dock → Appearance draws its tiles with it too.
    internal static FrameworkElement StartMark(DockStartIcon icon, double size, Brush ink)
    {
        if (icon == DockStartIcon.Dots)
        {
            var dots = new System.Windows.Controls.Primitives.UniformGrid { Rows = 3, Columns = 3, Width = size, Height = size };
            for (int i = 0; i < 9; i++)
                dots.Children.Add(new System.Windows.Shapes.Ellipse { Fill = ink, Margin = new Thickness(size / 13.0) });
            return dots;
        }
        if (icon != DockStartIcon.Windows)
            return new TextBlock
            {
                Text = icon switch { DockStartIcon.DeckIsland => "D", DockStartIcon.Rocket => "🚀", DockStartIcon.Sparkle => "✦", _ => "★" },
                FontSize = size, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };

        var windows = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
        for (int i = 0; i < 2; i++)
        {
            windows.RowDefinitions.Add(new RowDefinition());
            windows.ColumnDefinitions.Add(new ColumnDefinition());
        }
        for (int i = 0; i < 4; i++)
        {
            var pane = new Border { Background = ink, Margin = new Thickness(0.75) };
            Grid.SetRow(pane, i / 2);
            Grid.SetColumn(pane, i % 2);
            windows.Children.Add(pane);
        }
        return windows;
    }

    // The bar's colour moved toward its ink, so it suits any theme.
    private Color Lifted(double by)
    {
        var ink = ((SolidColorBrush)_ink).Color;
        byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * by);
        return Color.FromRgb(Mix(_tint.R, ink.R), Mix(_tint.G, ink.G), Mix(_tint.B, ink.B));
    }

    private FrameworkElement Pill(string name, params FrameworkElement[] parts)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var part in parts)
        {
            if (row.Children.Count > 0) part.Margin = new Thickness(4, 0, 0, 0);
            row.Children.Add(part);
        }
        var pill = new Border
        {
            Padding = new Thickness(10, 0, 10, 0),
            Height = _tiles ? Height : Math.Round(Height * 0.68),
            CornerRadius = new CornerRadius(_tiles ? 12 : Height / 2),
            Background = _tiles ? null : _highContrast ? SystemColors.WindowBrush
                : MediaFill(0.15),
            Child = row,
        };
        FrameworkElement button = PreviewButton(name, pill);
        return _tiles ? Surface(button, TileRadius()) : button;
    }

    private FrameworkElement Slot(string name, FrameworkElement content, int? width = null, bool open = false, bool active = false, DockProgress? progress = null, bool plate = false)
    {
        // 0: as wide as the content.
        var slot = new Grid { Width = width == 0 ? double.NaN : width ?? _icon + 16, Height = Height };
        content.VerticalAlignment = VerticalAlignment.Center;
        content.HorizontalAlignment = HorizontalAlignment.Center;
        plate &= _settings.IconBackground;
        // The tiles shape already gives each item a shape of its own, which the plate fills.
        // Elsewhere it is 5 px wider than the icon on each side, less where the slot is narrower.
        double beside = double.IsNaN(slot.Width) ? 3 : Math.Clamp((slot.Width - _icon - 10) / 2, 1, 3), over = Math.Max(3, Math.Floor((Height - _icon - 10) / 2));
        var rim = _tiles ? default : new Thickness(beside, over, beside, over);
        var round = new CornerRadius(_tiles ? TileRadius() : 9);
        if (plate) slot.Children.Add(new Border
        {
            Margin = rim, CornerRadius = round, IsHitTestVisible = false, BorderThickness = new Thickness(1),
            Background = _highContrast ? SystemColors.WindowBrush : Frozen(Lifted(_glass == DockBarGlass.Off ? 0.1 : 0.16) with { A = (byte)(_glass == DockBarGlass.Off ? 0xD9 : 0x73) }), BorderBrush = _highContrast ? _ink : MediaFill(0.14),
        });
        slot.Children.Add(content);
        if (progress is not null)
            slot.Children.Add(ProgressLine(progress, DockReplacementAppearance.AppMark(_settings.Indicator, active).Height));
        else if (open)
        {
            var (markWidth, markHeight) = DockReplacementAppearance.AppMark(_settings.Indicator, active);
            slot.Children.Add(new Border
            {
                Height = markHeight, Width = markWidth, Background = _ink, CornerRadius = new CornerRadius(markHeight / 2.0),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, !plate || _tiles ? Math.Max(1, Math.Round((Height - _icon - markHeight * 2) / 4))
                    // Under the plate where there is room, else just inside it.
                    : rim.Bottom >= markHeight + 2 ? Math.Floor((rim.Bottom - markHeight) / 2) : rim.Bottom + 1),
            });
        }
        var button = BarButton(name, slot);
        if (plate && !_tiles) { button.SetValue(StateInsetProperty, rim); button.SetValue(StateRadiusProperty, round); }
        return _tiles ? Surface(button, TileRadius()) : button;
    }

    private double TileRadius() => _glass == DockBarGlass.LiquidGlassPlus ? Height * .45 : 12;

    // How far a bar item's hover and press fill stays inside its hit area.
    private static readonly DependencyProperty StateInsetProperty =
        DependencyProperty.RegisterAttached("StateInset", typeof(Thickness), typeof(DockReplacementBar), new PropertyMetadata(default(Thickness)));
    private static readonly DependencyProperty StateRadiusProperty =
        DependencyProperty.RegisterAttached("StateRadius", typeof(CornerRadius), typeof(DockReplacementBar), new PropertyMetadata(new CornerRadius(11)));

    // An item as tall as the bar: its hover fill hugs what it shows instead of the whole hit area. A pill or a tile fills its own shape, as tall and as round.
    private Button BarButton(string name, FrameworkElement content)
    {
        var button = PreviewButton(name, content);
        if (_tiles) return button;
        if (content.Height < Height && content is Border pill)
        {
            double rim = (Height - pill.Height) / 2;
            button.SetValue(StateInsetProperty, new Thickness(0, rim, 0, rim));
            button.SetValue(StateRadiusProperty, pill.CornerRadius);
        }
        if (content.Height != Height) return button;
        void Hug(double bodyHeight)
        {
            var (x, y) = DockReplacementLayout.StateInset(Height, bodyHeight);
            button.SetValue(StateInsetProperty, new Thickness(x, y, x, y));
        }
        Hug(0);
        if (content is Border { Child: FrameworkElement body }) body.SizeChanged += (_, e) => Hug(e.NewSize.Height);
        return button;
    }

    private Button PreviewButton(string name, FrameworkElement content)
    {
        var layer = new FrameworkElementFactory(typeof(Border), "StateLayer");
        layer.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        layer.SetValue(Border.CornerRadiusProperty, new CornerRadius(_tiles ? TileRadius() : 12));
        var stack = new FrameworkElementFactory(typeof(Grid));
        layer.AppendChild(stack);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = layer };
        if (_highContrast)
        {
            foreach (var property in new[] { Button.IsMouseOverProperty, Button.IsPressedProperty })
            {
                var trigger = new Trigger { Property = property, Value = true };
                trigger.Setters.Add(new Setter(Border.BorderBrushProperty, SystemColors.HighlightBrush, "StateLayer"));
                trigger.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "StateLayer"));
                template.Triggers.Add(trigger);
            }
        }
        else
        {
            // The hover and press layers fade in and out, as Crest's state layer.
            AddFade("Hover", Button.IsMouseOverProperty, Color.FromArgb(26, 160, 160, 160));
            AddFade("Press", Button.IsPressedProperty, Color.FromArgb(32, 160, 160, 160));
        }
        stack.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var button = new Button { Template = template, Content = content };
        AutomationProperties.SetName(button, name);
        return button;

        void AddFade(string part, DependencyProperty property, Color color)
        {
            var fade = new FrameworkElementFactory(typeof(Border), part);
            fade.SetValue(Border.BackgroundProperty, new SolidColorBrush(color));
            fade.SetValue(Border.CornerRadiusProperty, _tiles ? new CornerRadius(TileRadius()) : new TemplateBindingExtension(StateRadiusProperty));
            fade.SetValue(MarginProperty, new TemplateBindingExtension(StateInsetProperty));
            fade.SetValue(OpacityProperty, 0.0);
            fade.SetValue(IsHitTestVisibleProperty, false);
            stack.AppendChild(fade);
            var trigger = new Trigger { Property = property, Value = true };
            Storyboard To(double opacity)
            {
                var animation = new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(ReducedMotion ? 0 : 180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                Storyboard.SetTargetName(animation, part);
                Storyboard.SetTargetProperty(animation, new PropertyPath(OpacityProperty));
                return new Storyboard { Children = { animation } };
            }
            trigger.EnterActions.Add(new BeginStoryboard { Storyboard = To(1) });
            trigger.ExitActions.Add(new BeginStoryboard { Storyboard = To(0) });
            template.Triggers.Add(trigger);
        }
    }

    private TextBlock Text(string text, double size = 12, Brush? ink = null) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = _highContrast ? _ink : ink ?? _ink,
        TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    private TextBlock Glyph(string glyph, double size, Brush? ink = null) => new()
    {
        Text = glyph, FontFamily = Symbols, FontSize = size, Foreground = _highContrast ? _ink : ink ?? _ink,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private sealed class ZonePanel(int zoneGap) : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement child in InternalChildren)
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            double width = double.IsPositiveInfinity(availableSize.Width)
                ? InternalChildren.Cast<UIElement>().Sum(child => child.DesiredSize.Width)
                : availableSize.Width;
            return new Size(width, InternalChildren.Cast<UIElement>().Max(child => child.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size size)
        {
            var left = InternalChildren[0];
            var center = InternalChildren[1];
            var right = InternalChildren[2];
            double leftWidth = left.DesiredSize.Width;
            double centerWidth = center.DesiredSize.Width;
            double rightWidth = right.DesiredSize.Width;
            double leftGap = leftWidth > 0 && centerWidth > 0 ? zoneGap : 0;
            double rightGap = rightWidth > 0 && centerWidth > 0 ? zoneGap : 0;
            double middle = DockReplacementLayout.CenterStart(size.Width, leftWidth + leftGap,
                centerWidth, rightWidth + rightGap);
            Place(left, 0);
            Place(center, middle);
            double afterCenter = middle + centerWidth + rightGap;
            if (centerWidth == 0 && leftWidth > 0 && rightWidth > 0)
                afterCenter = leftWidth + zoneGap;
            Place(right, Math.Max(afterCenter, size.Width - rightWidth));
            return size;

            void Place(UIElement child, double x) =>
                child.Arrange(new Rect(x, 0, child.DesiredSize.Width, size.Height));
        }
    }
}
