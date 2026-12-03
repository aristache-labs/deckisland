using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

// Ported from BrimDeck's AgendaFields.cs: the drawing and the text boxes the notices page uses. step 11: the planner's form fields
// (AgendaTextField, AgendaTimeField, AgendaDateField and the rest of the file) come with the planner.

// Drawing shared by the planner page and its fields: text at a fixed line height, stroked icons in a fixed 24 unit box (so they sit
// centred whatever their own bounds), and the theme's colors at a given opacity.
internal static class AgendaDraw
{
    public static TextBlock Words(string text, double size, double line, string color, FontWeight? weight = null, bool wrap = false)
    {
        var block = new TextBlock
        {
            Text = text, FontFamily = UI.PanelFont, FontSize = size, Foreground = UI.Brush(color), FontWeight = weight ?? FontWeights.Normal,
            LineHeight = line, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis
        };
        Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
        return block;
    }

    // A 24 unit drawing shown at size, stroked as the page switch's icons are.
    public static Viewbox Icon(string data, double size, string color, double stroke = 1.65)
    {
        var path = new Path { Data = Geometry.Parse(data), Stroke = UI.Brush(color), StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false };
    }

    // The color at opacity times its own.
    public static string Tint(string color, double opacity)
    {
        var c = (Color)ColorConverter.ConvertFromString(color);
        return Color.FromArgb((byte)Math.Round(c.A * Math.Clamp(opacity, 0, 1)), c.R, c.G, c.B).ToString(CultureInfo.InvariantCulture);
    }

    // An opaque color share of the way from under to over: the block view's blocks, which the "now" line runs under.
    public static string Mix(string under, string over, double share)
    {
        var a = (Color)ColorConverter.ConvertFromString(under);
        var b = (Color)ColorConverter.ConvertFromString(over);
        byte Part(byte x, byte y) => (byte)Math.Round(x + (y - x) * share);
        return Color.FromRgb(Part(a.R, b.R), Part(a.G, b.G), Part(a.B, b.B)).ToString(CultureInfo.InvariantCulture);
    }

    public static double Width(string text, double size, FontWeight? weight = null)
        => new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(UI.PanelFont, FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal),
            size, Brushes.White, 1).WidthIncludingTrailingWhitespace;

    // A button that draws only its content; hover and press are the caller's (paint gets over and down).
    public static Button Bare(object content, string name, Action click, Action<bool, bool>? paint = null)
    {
        var button = new Button
        {
            Content = content, Cursor = Cursors.Hand, Focusable = false, Background = Brushes.Transparent,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) }
        };
        AutomationProperties.SetName(button, name);
        if (paint is not null)
        {
            Feedback.SetOwnHover(button, true);
            bool over = false, down = false;
            button.MouseEnter += (_, _) => paint(over = true, down);
            button.MouseLeave += (_, _) => paint(over = false, down = false);
            button.PreviewMouseLeftButtonDown += (_, _) => paint(over, down = true);
            button.PreviewMouseLeftButtonUp += (_, _) => paint(over, down = false);
        }
        button.Click += (_, e) => { e.Handled = true; click(); };
        button.MouseRightButtonUp += (_, e) => e.Handled = true;
        return button;
    }

    // A face with a fill that changes under the pointer. rest: its fill at rest, or transparent; hover: its fill under the pointer,
    // by default the hover fill on a bare face and the selected fill on a filled one. Pressed, it takes the pressed fill.
    public static Button Face(PanelLook look, FrameworkElement child, string name, Action click, double height, double radius, Thickness padding, string? rest = null, string? hover = null)
    {
        var face = new Border { Height = height, CornerRadius = new CornerRadius(look.Corner(radius)), Padding = padding, Child = child, Background = rest is null ? Brushes.Transparent : UI.Brush(rest) };
        string over = hover ?? (rest is null ? look.Hex("hover") : look.FillSelected);
        var button = Bare(face, name, click, (on, down) =>
            face.Background = down ? UI.Brush(look.Hex("pressed")) : on ? UI.Brush(over) : rest is null ? Brushes.Transparent : UI.Brush(rest));
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : .4;
        return button;
    }

    // A small icon button (24 x 20, the icon at 13): the month's arrows, a to-do's actions.
    public static Button IconButton(PanelLook look, string data, string name, Action click, double width = 24, double height = 20, double icon = 13)
    {
        var glyph = Icon(data, icon, look.Secondary);
        glyph.HorizontalAlignment = HorizontalAlignment.Center; glyph.VerticalAlignment = VerticalAlignment.Center;
        // In the exact middle, not moved to a whole pixel (CentredIcon).
        glyph.UseLayoutRounding = false;
        var grid = new Grid { Width = width, Children = { glyph } };
        var button = Face(look, grid, name, click, height, 6, new Thickness(0));
        button.ToolTip = name;
        return button;
    }

    // A capsule button of the forms (24 high): the fill (over the form's own), or the text color for the main one.
    public static Button Pill(PanelLook look, string text, Action click, bool main = false, bool danger = false)
    {
        string fill = main ? look.Primary : look.Fill;
        var label = Label(text, 12, main ? look.Hex("surface") : danger ? look.Hex("danger") : look.Primary, FontWeights.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var face = new Border { Height = 24, CornerRadius = new CornerRadius(look.Corner(12)), Padding = new Thickness(12, 0, 12, 0), Background = UI.Brush(fill), Child = label };
        label.FitHeight(face, 24);
        var button = Bare(face, text, click, (over, down) =>
        {
            if (main) face.Opacity = down ? .76 : over ? .88 : 1;
            else face.Background = UI.Brush(down ? look.Hex("pressed") : over ? look.FillSelected : fill);
        });
        button.IsEnabledChanged += (_, _) => { button.Opacity = button.IsEnabled ? 1 : .4; button.Cursor = button.IsEnabled ? Cursors.Hand : Cursors.Arrow; };
        return button;
    }

    // A button's words, centred top to bottom in the height they are given by their letters as drawn (InkCentredText), whatever
    // the font and display scale. Words centres its line box instead, and the panel font's Chinese sits about 1 DIP low in it.
    // The text keeps the font's own line height: InkCentredText measures the letters in that line.
    public static InkCentredText Label(string text, double size, string color, FontWeight? weight = null)
    {
        var block = new TextBlock { Text = text, FontFamily = UI.PanelFont, FontSize = size, Foreground = UI.Brush(color), FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
        Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
        return new InkCentredText(block) { VerticalAlignment = VerticalAlignment.Stretch };
    }

    // An icon beside a Label: centred top to bottom exactly, not moved to a whole device pixel, so that its middle meets the
    // middle of the label's letters at any display scale. The icons are drawn centred in their 24 unit box.
    public static Viewbox CentredIcon(string data, double size, string color)
    {
        var icon = Icon(data, size, color);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.UseLayoutRounding = false;
        return icon;
    }

    // A label's box is height tall, or one device pixel taller where that leaves the letters exactly in its middle
    // (InkCentredText.FitHeight); words: everything the label may show.
    public static void Fit(Button button, InkCentredText label, double height, params string[] words)
    {
        if (button.Content is FrameworkElement face) label.FitHeight(face, height, words);
    }

    // A segmented switch: a track, and on it the chosen segment's fill. The other segments take no fill under the pointer; their
    // content turns brighter (brighten), so the switch reads as one control. The segments are equally wide, or each as wide as its
    // content with gap between them when fit (the notices page's source filter, whose words differ in length).
    //
    // The fill lies under the segments and is placed on the chosen one once they are laid out. from: the segment chosen before,
    // when the switch is drawn anew for another choice (the page draws its head again on each choice); the fill then glides from
    // it to the chosen one, as the panel's page switch does (Soft.Choose, Soft.Follow), unless animate is false.
    public static Border Segments(PanelLook look, IReadOnlyList<Button> segments, int chosen, int? from, bool animate, bool fit = false, double gap = 0)
    {
        Panel row = fit ? new StackPanel { Orientation = Orientation.Horizontal } : new UniformGrid { Rows = 1 };
        for (int i = 0; i < segments.Count; i++)
        {
            if (fit && i > 0) segments[i].Margin = new Thickness(gap, 0, 0, 0);
            row.Children.Add(segments[i]);
        }
        var shift = new TranslateTransform();
        var fill = new Border { Background = UI.Brush(look.FillSelected), CornerRadius = new CornerRadius(look.Corner(SegmentRadius)), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch, RenderTransform = shift, IsHitTestVisible = false, Visibility = Visibility.Hidden };
        bool placed = false;
        row.SizeChanged += (_, _) => Place();
        foreach (var segment in segments) segment.SizeChanged += (_, _) => Place();
        return new Border { Background = UI.Brush(look.Hex("switchFill")), CornerRadius = new CornerRadius(look.Corner(SegmentRadius + SegmentInset)), Padding = new Thickness(SegmentInset),
            Child = new Grid { Children = { fill, row } }, VerticalAlignment = VerticalAlignment.Center };

        // When the segments are laid out or change size (their words change with the counts): the fill takes the chosen one's place.
        void Place()
        {
            if (chosen < 0 || chosen >= segments.Count || segments[chosen] is not { ActualWidth: > 0 } target) return;
            double x = target.TranslatePoint(new Point(), row).X;
            if (placed && Math.Abs(shift.X - x) < .01 && Math.Abs(fill.Width - target.ActualWidth) < .01) return;
            fill.Width = target.ActualWidth;
            if (!placed && from is int was && was != chosen && was >= 0 && was < segments.Count && animate)
            {
                shift.X = segments[was].TranslatePoint(new Point(), row).X;
                Soft.Glide(shift, TranslateTransform.XProperty, x, true, Soft.Choose);
                // Segments of their own widths: the fill takes the new width on the way, from the one it leaves.
                if (fit && segments[was].ActualWidth > 0)
                {
                    fill.Width = segments[was].ActualWidth;
                    Soft.Glide(fill, FrameworkElement.WidthProperty, target.ActualWidth, true, Soft.Choose);
                }
            }
            else if (!placed || shift.HasAnimatedProperties == false) shift.X = x;
            placed = true;
            fill.Visibility = Visibility.Visible;
        }
    }

    public static Button Segment(PanelLook look, FrameworkElement content, string name, bool on, Action click, Action<bool> brighten, double height, Thickness padding)
    {
        content.HorizontalAlignment = HorizontalAlignment.Center;
        var face = new Border { Height = height, CornerRadius = new CornerRadius(look.Corner(SegmentRadius)), Padding = padding, Child = content, Background = Brushes.Transparent };
        var button = Bare(face, name, on ? () => { } : click, (over, down) =>
        {
            if (on) return;
            brighten(over);
            face.Opacity = down ? .6 : 1;
        });
        if (on) button.Cursor = Cursors.Arrow;
        return button;
    }

    private const double SegmentRadius = 6, SegmentInset = 2;

    public const string Chevron = "m6 9 6 6 6-6", Left = "m15 18-6-6 6-6", Right = "m9 18 6-6-6-6", Plus = "M5 12h14M12 5v14";
}

// The fields of the planner's forms, made to be used on any page of the panel: the planner's event form and to-do rows, and the
// notices page's form for adding a notice to the planner. Each draws from the panel's look and takes the keyboard through the
// panel's own typing (MainWindow.TakeKeyboardOnClick), passed in as keyboard: the panel does not hold the keyboard otherwise.
internal static class AgendaFields
{
    // A text box without a frame of its own: the caller's fill shows through; an accent ring while it has the keyboard when ring.
    public static TextBox Box(PanelLook look, Action<TextBox> keyboard, double size = 12.5, bool ring = true)
    {
        var frame = new FrameworkElementFactory(typeof(Border), "Frame");
        frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        frame.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(look.Corner(8)));
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
        host.SetValue(ScrollViewer.FocusableProperty, false);
        frame.AppendChild(host);
        var box = new LetterBox
        {
            Template = new ControlTemplate(typeof(TextBox)) { VisualTree = frame }, FontFamily = UI.PanelFont, FontSize = size, Foreground = UI.Brush(look.Primary),
            CaretBrush = UI.Brush(look.Primary), SelectionBrush = UI.Brush(look.Accent), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(0), Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, FocusVisualStyle = null
        };
        InputMethod.SetIsInputMethodEnabled(box, true);
        if (ring)
        {
            box.BorderThickness = new Thickness(1.5);
            box.GotKeyboardFocus += (_, _) => box.BorderBrush = UI.Brush(look.Accent);
            box.LostKeyboardFocus += (_, _) => box.BorderBrush = Brushes.Transparent;
        }
        keyboard(box);
        return box;
    }

    // A hint for box, laid over it: a box like it (LetterBox, its template, font, padding and frame) that only shows the words, so
    // they are where the typed words will be to the pixel at any display scale. It takes no pointer, focus or keyboard.
    public static TextBox Hint(TextBox box, string text, string color)
    {
        var hint = new LetterBox
        {
            Silent = true, Template = box.Template, Text = text, FontFamily = box.FontFamily, FontSize = box.FontSize, FontWeight = box.FontWeight, Foreground = UI.Brush(color),
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = box.BorderThickness, Padding = box.Padding, Margin = box.Margin,
            VerticalContentAlignment = box.VerticalContentAlignment, TextAlignment = box.TextAlignment, IsReadOnly = true, Focusable = false, IsTabStop = false,
            IsHitTestVisible = false, IsUndoEnabled = false, Sample = (box as LetterBox)?.Sample
        };
        return hint;
    }

    // The panel's check box: a 14 DIP rounded square, filled with a tick when checked.
    public static ToggleButton Check(PanelLook look, bool isChecked, string name)
    {
        var box = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(look.Corner(4)), BorderThickness = new Thickness(1.5) };
        var tick = new Path { Data = Geometry.Parse("M3.6,7.2 L6,9.5 L10.4,4.7"), StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            Stroke = UI.Brush(look.Hex("surface")) };
        var face = new Grid { Width = 14, Height = 14, Background = Brushes.Transparent, Children = { box, new Canvas { Width = 14, Height = 14, Children = { tick } } } };
        var toggle = new ToggleButton { Content = face, Cursor = Cursors.Hand, Focusable = false, IsChecked = isChecked, VerticalAlignment = VerticalAlignment.Top,
            Template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) } };
        Feedback.SetOwnHover(toggle, true);
        bool over = false;
        void Paint()
        {
            bool on = toggle.IsChecked == true;
            string edge = over ? look.Secondary : look.Tertiary;
            box.BorderBrush = UI.Brush(edge);
            box.Background = on ? UI.Brush(edge) : Brushes.Transparent;
            tick.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        toggle.Checked += (_, _) => Paint(); toggle.Unchecked += (_, _) => Paint();
        toggle.MouseEnter += (_, _) => { over = true; Paint(); }; toggle.MouseLeave += (_, _) => { over = false; Paint(); };
        AutomationProperties.SetName(toggle, name);
        Paint();
        return toggle;
    }
}

// A text box whose one line of letters sits in the middle of its height as drawn, the way the panel's button labels do
// (InkCentredText): a TextBox centres its line box, in which the panel font's Chinese sits about 1 DIP low (2 to 4 device pixels
// at 150% and more). Sample: the letters it centres ("中" for Chinese words, anything else for figures); null leaves the box as
// it is. Its hint takes the same Sample (InkCentredText.Sample), so the hint is where the typed words go.
//
// A text box lays its line out unlike a TextBlock (at 100% its letters came 0.7 pixel lower than a TextBlock's in the same font),
// so the letters are measured in a box like this one: Sample drawn once in it for each font, size and display scale, against the
// top of its line (WPF's TextBoxView). After each layout, as InkCentredLabel does for the settings buttons, this box's line is
// found where it was laid out and moved by whole device pixels to put the letters' middle at the box's.
internal sealed class LetterBox : TextBox
{
    private static readonly Dictionary<(string, string, double, int, TextFormattingMode, double, double, VerticalAlignment, Thickness, Thickness), (double Top, double Bottom)> Spans = [];
    private string? _sample;
    private FrameworkElement? _host, _line;
    private readonly TranslateTransform _shift = new();

    public LetterBox()
    {
        Loaded += (_, _) => { LayoutUpdated -= Recentre; LayoutUpdated += Recentre; };
        Unloaded += (_, _) => LayoutUpdated -= Recentre;
        SizeChanged += Recentre;
    }

    public string? Sample { get => _sample; set { _sample = value; Recentre(null, EventArgs.Empty); } }

    // A box that only shows words (a hint, AgendaFields.Hint): not offered to screen readers, which read the hint as the real box's name.
    public bool Silent { get; init; }

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => Silent ? null! : base.OnCreateAutomationPeer();

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _host = GetTemplateChild("PART_ContentHost") as FrameworkElement;
        _line = null;
        if (_host is not null) _host.RenderTransform = _shift;
    }

    private void Recentre(object? sender, EventArgs e)
    {
        if (_host is null || ActualHeight <= 0) return;
        if (_sample is null) { _shift.Y = 0; return; }
        double pixels = UI.PixelsPerDip(this);
        if (pixels <= 0 || (_line ??= Line(_host)) is not { } line || Template is null) return;
        var (top, bottom) = Span(pixels);
        // Where the line's top is in the box without the shift, and the whole pixels that bring the letters' middle to the box's.
        // Where none does (an odd number of pixels left above and below them), they go half a pixel up rather than down: rounded to
        // even, the time fields' figures sat half a pixel low at some scales and high at others.
        double at = line.TransformToAncestor(this).Transform(new Point()).Y - _shift.Y;
        double shift = Math.Ceiling((ActualHeight / 2 - (at + (top + bottom) / 2)) * pixels - .5) / pixels;
        if (Math.Abs(shift - _shift.Y) > 1e-6) _shift.Y = shift;
    }

    // Where Sample's letters start and end below the top of the line, in DIP, drawn in a box with this one's template and font, as
    // tall as this one and its line placed as this one's is (the same frame, padding and alignment). Where the line is centred on
    // half a pixel (a 17 high line in a 28 high field at 100%), layout rounding moves the line a whole pixel but its letters are
    // drawn from where it would have been, a pixel lower in it than in a box only as tall as its line: measured so, the time
    // fields' figures stayed 1.5 pixels low.
    private (double Top, double Bottom) Span(double pixels)
    {
        var mode = TextOptions.GetTextFormattingMode(this);
        // The boxes' templates differ only in their corners (AgendaFields.Box), which do not move the line.
        var key = (_sample!, FontFamily.Source, FontSize, FontWeight.ToOpenTypeWeight(), mode, pixels, ActualHeight, VerticalContentAlignment, BorderThickness, Padding);
        if (Spans.TryGetValue(key, out var span)) return span;
        var probe = new TextBox { Template = Template, Text = _sample, FontFamily = FontFamily, FontSize = FontSize, FontWeight = FontWeight, FontStyle = FontStyle,
            Foreground = Brushes.White, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = BorderThickness, Padding = Padding,
            Height = ActualHeight, VerticalContentAlignment = VerticalContentAlignment, UseLayoutRounding = true };
        TextOptions.SetTextFormattingMode(probe, mode);
        VisualTreeHelper.SetRootDpi(probe, new DpiScale(pixels, pixels));
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        probe.Arrange(new Rect(probe.DesiredSize));
        var (top, bottom) = InkCentredText.Ink(probe, pixels);
        double lineTop = Line(probe) is { } line ? line.TransformToAncestor(probe).Transform(new Point()).Y : 0;
        span = (top - lineTop, bottom - lineTop);
        if (Spans.Count > 32) Spans.Clear();
        Spans[key] = span;
        return span;
    }

    // The element the box draws its lines in (WPF's TextBoxView), whose top is the first line's.
    private static FrameworkElement? Line(DependencyObject node)
    {
        for (int i = 0, count = VisualTreeHelper.GetChildrenCount(node); i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is FrameworkElement element && child.GetType().Name == "TextBoxView") return element;
            if (Line(child) is { } found) return found;
        }
        return null;
    }
}

// A child (a check box, a due day) set beside the first line of a text of fixed line height (Reference, a TextBlock with
// LineHeight), its middle level with the middle of that line's letters as drawn at the display scale in use, on whole device
// pixels. Laid out from the top of the text's first line. The reference need not be shown: only its font and line are read.
internal sealed class InkLineAligned : Decorator
{
    public InkLineAligned(TextBlock reference, UIElement child) { Reference = reference; Child = child; VerticalAlignment = VerticalAlignment.Top; }

    public TextBlock Reference { get; }

    protected override Size MeasureOverride(Size constraint)
    {
        Child?.Measure(constraint);
        double line = double.IsFinite(Reference.LineHeight) ? Reference.LineHeight : 0;
        return Child is null ? new Size() : new Size(Child.DesiredSize.Width, Math.Max(line, Top() + Child.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        Child?.Arrange(new Rect(0, Top(), size.Width, Child.DesiredSize.Height));
        return size;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) => InvalidateMeasure();

    // The child's top: its middle at the letters' middle (Chinese letters for Chinese text, capitals otherwise), on a whole pixel.
    private double Top()
    {
        if (Child is null) return 0;
        double pixels = UI.PixelsPerDip(this);
        if (pixels <= 0) return 0;
        var (top, bottom) = InkCentredText.InkSpan(Reference, Reference.Text, pixels, ownLine: true);
        return Math.Max(0, Math.Round(((top + bottom) / 2 - Child.DesiredSize.Height / 2) * pixels) / pixels);
    }
}
