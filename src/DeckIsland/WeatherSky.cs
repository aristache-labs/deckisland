using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

// The weather page's "now" card: a sky behind the left column in the spirit of the iOS Weather app, by the weather and by day or
// night. A gradient blended over the theme's surface (strong enough to read as sky, weak enough that the theme's text stays
// readable), a scrim under the readings, and a few soft parts that move: stars that twinkle at night, clouds that drift, rain and
// snow that fall, haze that slides, a flash in a storm. Under reduced motion (Soft.For) the parts stand still. The animations run
// only while the card is visible (as WeatherSprites' icons) at 30 frames a second, on at most a couple of dozen elements.
internal sealed partial class WeatherView
{
    private enum SkyKind { Clear, Partly, Cloudy, Fog, Rain, Snow, Storm }

    private FrameworkElement Sky(WeatherSnapshot s)
    {
        int code = s.WeatherCode ?? 3;
        var kind = code switch
        {
            0 => SkyKind.Clear,
            1 or 2 => SkyKind.Partly,
            45 or 48 => SkyKind.Fog,
            95 or 96 or 97 or 99 => SkyKind.Storm,
            _ when WeatherText.Snow(code) => SkyKind.Snow,
            _ when WeatherText.Precipitation(code) => SkyKind.Rain,
            _ => SkyKind.Cloudy
        };
        var card = WeatherSkyArt.Build(kind is SkyKind.Clear ? "clear" : kind.ToString().ToLowerInvariant(), s.IsDay, Look, Soft.For(_app.Settings));
        // Behind the column with room around its words: into the page's margins, short of the line between the columns.
        card.Margin = new Thickness(-6, -4, 6, 0);
        SetColumnSpan(card, 2);
        return card;
    }
}

internal static class WeatherSkyArt
{
    private const int FrameRate = 30;

    // The gradient, top to bottom, of each sky by day and by night.
    internal static (string Top, string Bottom) Colors(string kind, bool day) => (kind, day) switch
    {
        ("clear", true) => ("#2F80D6", "#7DB9EE"),
        ("clear", false) => ("#0A1633", "#1F3060"),
        ("partly", true) => ("#4A86C5", "#93B7DA"),
        ("partly", false) => ("#141F3C", "#2E3C60"),
        ("fog", true) => ("#8A949C", "#BCC3C8"),
        ("fog", false) => ("#363C43", "#555C63"),
        ("rain", true) => ("#3C5674", "#6F8CA8"),
        ("rain", false) => ("#18222F", "#2E3C4F"),
        ("snow", true) => ("#8AA4C0", "#D0DCE8"),
        ("snow", false) => ("#26324A", "#47556E"),
        ("storm", _) => ("#28243C", "#4C4766"),
        (_, true) => ("#687789", "#A2AEBC"),
        _ => ("#262D38", "#424B58")
    };

    internal static Border Build(string kind, bool day, PanelLook look, bool motion)
    {
        string surface = WeatherInks.Flat(look, look.Hex("surface"));
        // How much of the sky shows over the surface: more on a dark theme, whose light text reads on it.
        double strength = look.Current.IsDark ? .78 : .5;
        var (top, bottom) = Colors(kind, day);
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(.3, 1) };
        gradient.GradientStops.Add(new GradientStop(Color(AgendaDraw.Mix(surface, top, strength)), 0));
        gradient.GradientStops.Add(new GradientStop(Color(AgendaDraw.Mix(surface, bottom, strength)), 1));
        gradient.Freeze();
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var card = new Border
        {
            CornerRadius = new CornerRadius(look.Corner(14)), Background = gradient, IsHitTestVisible = false, ClipToBounds = true,
            Child = new Grid { Children = { canvas, Scrim(surface) } }
        };
        var animations = new List<(IAnimatable Target, DependencyProperty Property, AnimationTimeline Animation)>();
        void Run(IAnimatable target, DependencyProperty property, AnimationTimeline animation)
        {
            Timeline.SetDesiredFrameRate(animation, FrameRate);
            animation.Freeze();
            animations.Add((target, property, animation));
        }
        // The parts are placed once the card has its size; they are placed again only when it changes.
        card.SizeChanged += (_, e) =>
        {
            foreach (var (target, property, _) in animations) target.BeginAnimation(property, null);
            animations.Clear();
            canvas.Children.Clear();
            Fill(canvas, kind, day, e.NewSize.Width, e.NewSize.Height, motion ? Run : null);
            if (card.IsVisible) foreach (var (target, property, animation) in animations) target.BeginAnimation(property, animation);
        };
        card.IsVisibleChanged += (_, _) =>
        {
            foreach (var (target, property, animation) in animations) target.BeginAnimation(property, card.IsVisible ? animation : null);
        };
        return card;
    }

    // The theme's surface rising from the bottom, under the readings and the update time.
    private static Border Scrim(string surface)
    {
        var c = Color(surface);
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, c.R, c.G, c.B), .45));
        brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(120, c.R, c.G, c.B), 1));
        brush.Freeze();
        return new Border { Background = brush, IsHitTestVisible = false };
    }

    private static void Fill(Canvas canvas, string kind, bool day, double width, double height,
        Action<IAnimatable, DependencyProperty, AnimationTimeline>? run)
    {
        if (width <= 0 || height <= 0) return;
        // A fixed seed: the same sky every time the card is drawn, rather than parts jumping about on each refresh.
        var random = new Random(kind.GetHashCode() & 0xFFFF ^ (day ? 1 : 2));
        double Next(double from, double to) => from + random.NextDouble() * (to - from);
        switch (kind)
        {
            case "clear" when day:
                Sun(canvas, width, run);
                break;
            case "clear":
                Stars(canvas, width, height, 16, Next, run);
                break;
            case "partly":
                if (day) Sun(canvas, width, run); else Stars(canvas, width, height, 9, Next, run);
                Clouds(canvas, width, height, 2, .16, Next, run);
                break;
            case "cloudy":
                Clouds(canvas, width, height, 3, .2, Next, run);
                break;
            case "fog":
                Haze(canvas, width, height, Next, run);
                break;
            case "rain":
                Clouds(canvas, width, height, 2, .14, Next, run);
                Falling(canvas, width, height, 18, snow: false, Next, run);
                break;
            case "snow":
                Falling(canvas, width, height, 16, snow: true, Next, run);
                break;
            case "storm":
                Clouds(canvas, width, height, 2, .12, Next, run);
                Falling(canvas, width, height, 14, snow: false, Next, run);
                Flash(canvas, width, height, run);
                break;
        }
    }

    // A warm glow high at the right that breathes slowly.
    private static void Sun(Canvas canvas, double width, Action<IAnimatable, DependencyProperty, AnimationTimeline>? run)
    {
        var brush = new RadialGradientBrush(System.Windows.Media.Color.FromArgb(110, 255, 236, 170), System.Windows.Media.Color.FromArgb(0, 255, 236, 170));
        var glow = new Ellipse { Width = 220, Height = 220, Fill = brush, Opacity = .9 };
        Canvas.SetLeft(glow, width - 150); Canvas.SetTop(glow, -110);
        canvas.Children.Add(glow);
        run?.Invoke(glow, UIElement.OpacityProperty, new DoubleAnimation(.65, 1, TimeSpan.FromSeconds(5)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
    }

    private static void Stars(Canvas canvas, double width, double height, int count, Func<double, double, double> next,
        Action<IAnimatable, DependencyProperty, AnimationTimeline>? run)
    {
        for (int i = 0; i < count; i++)
        {
            double size = next(1.2, 2.4), rest = next(.35, .8);
            var star = new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = rest };
            Canvas.SetLeft(star, next(0, width)); Canvas.SetTop(star, next(0, height * .6));
            canvas.Children.Add(star);
            // Only some twinkle, each in its own time.
            if (i % 2 == 0)
                run?.Invoke(star, UIElement.OpacityProperty, new DoubleAnimation(rest, .1, TimeSpan.FromSeconds(next(1.6, 3.2)))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(next(0, 3)) });
        }
    }

    // Soft white clouds that drift a little way and back.
    private static void Clouds(Canvas canvas, double width, double height, int count, double alpha, Func<double, double, double> next,
        Action<IAnimatable, DependencyProperty, AnimationTimeline>? run)
    {
        byte a = (byte)Math.Round(255 * alpha);
        for (int i = 0; i < count; i++)
        {
            double w = next(width * .55, width * .9), h = w * next(.32, .42);
            var brush = new RadialGradientBrush(System.Windows.Media.Color.FromArgb(a, 255, 255, 255), System.Windows.Media.Color.FromArgb(0, 255, 255, 255));
            var shift = new TranslateTransform();
            var cloud = new Ellipse { Width = w, Height = h, Fill = brush, RenderTransform = shift };
            Canvas.SetLeft(cloud, next(-w * .3, width - w * .6)); Canvas.SetTop(cloud, next(-h * .3, height * .45));
            canvas.Children.Add(cloud);
            double reach = next(18, 36) * (i % 2 == 0 ? 1 : -1);
            run?.Invoke(shift, TranslateTransform.XProperty, new DoubleAnimation(0, reach, TimeSpan.FromSeconds(next(14, 22)))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }
    }

    // Wide bands of haze sliding slowly across.
    private static void Haze(Canvas canvas, double width, double height, Func<double, double, double> next,
        Action<IAnimatable, DependencyProperty, AnimationTimeline>? run)
    {
        for (int i = 0; i < 3; i++)
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 0));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(46, 255, 255, 255), .5));
            brush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1));
            var shift = new TranslateTransform();
            var band = new Rectangle { Width = width * 1.4, Height = next(22, 40), Fill = brush, RadiusX = 20, RadiusY = 20, RenderTransform = shift };
            Canvas.SetLeft(band, -width * .2); Canvas.SetTop(band, height * (.2 + i * .25));
            canvas.Children.Add(band);
            run?.Invoke(shift, TranslateTransform.XProperty, new DoubleAnimation(-30, 30, TimeSpan.FromSeconds(next(10, 16)))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }
    }

    // Rain streaks or snow flakes falling from above the card to below it, each on its own time.
    private static void Falling(Canvas canvas, double width, double height, int count, bool snow, Func<double, double, double> next,
        Action<IAnimatable, DependencyProperty, AnimationTimeline>? run)
    {
        for (int i = 0; i < count; i++)
        {
            var fall = new TranslateTransform();
            Shape part = snow
                ? new Ellipse { Width = next(2.5, 4.5), Height = 0, Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 255, 255, 255)) }
                : new Rectangle { Width = 1.2, Height = next(9, 14), RadiusX = .6, RadiusY = .6, Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(120, 225, 238, 255)) };
            if (snow) part.Height = part.Width;
            part.RenderTransform = snow ? fall : new TransformGroup { Children = { new SkewTransform(-12, 0), fall } };
            double start = next(0, height);
            Canvas.SetLeft(part, next(0, width)); Canvas.SetTop(part, -16);
            fall.Y = start;
            canvas.Children.Add(part);
            var seconds = snow ? next(5, 8) : next(.8, 1.3);
            run?.Invoke(fall, TranslateTransform.YProperty, new DoubleAnimation(-16, height + 16, TimeSpan.FromSeconds(seconds))
                { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-next(0, seconds)) });
            if (snow)
                run?.Invoke(fall, TranslateTransform.XProperty, new DoubleAnimation(-6, 6, TimeSpan.FromSeconds(next(1.8, 3)))
                    { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }
    }

    // A brief light over the whole card now and then.
    private static void Flash(Canvas canvas, double width, double height, Action<IAnimatable, DependencyProperty, AnimationTimeline>? run)
    {
        var light = new Rectangle { Width = width, Height = height, Fill = Brushes.White, Opacity = 0 };
        canvas.Children.Add(light);
        var flash = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(9), RepeatBehavior = RepeatBehavior.Forever };
        flash.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(6))));
        flash.KeyFrames.Add(new LinearDoubleKeyFrame(.16, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(6.08))));
        flash.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(6.3))));
        flash.KeyFrames.Add(new LinearDoubleKeyFrame(.1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(6.45))));
        flash.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(6.8))));
        run?.Invoke(light, UIElement.OpacityProperty, flash);
    }

    private static Color Color(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
