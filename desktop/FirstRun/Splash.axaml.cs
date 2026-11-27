using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Styling;

namespace Xenon;

// Splash plays xenon's launch: the two waves draw from opposite ends and
// cross, a glow flashes where they meet, and the mark flies to the first
// screen's mark once that screen is ready. It never holds the app back.
sealed partial class Splash : UserControl
{
    // A wave's length in strokes, since a dash is measured in stroke widths:
    // 282 units of the mark's 240 box, at 18 units a stroke.
    const double wave = 282.1 / 18;

    public Splash() => InitializeComponent();

    public void Play()
    {
        IsVisible = true;
        if (Motion.Reduced)
        {
            return; // the whole mark shows at once
        }
        _ = Draw(voice);
        _ = Draw(answer);
        _ = Glow();
    }

    Task Draw(Shape stroke)
    {
        stroke.StrokeDashArray = [wave, wave];
        return Run(stroke, Time("MotionMarkDraw"), Curve("CurveMarkDraw"), Shape.StrokeDashOffsetProperty, wave, 0.0);
    }

    // The glow grows in from 300 ms to 420 ms, then spreads and fades out by
    // 800 ms; delays on the animations keep it on the waves' clock.
    Task Glow()
    {
        var flash = Time("MotionMarkFlash");
        var rise = Time("MotionMarkRise");
        var fade = Time("MotionMarkFade");
        return Task.WhenAll(
            Run(glow, rise, Curve("CurveMarkRise"), OpacityProperty, 0.0, 1.0, flash),
            Grow(rise, Curve("CurveMarkRise"), 0.3, 1.1, flash),
            Run(glow, fade, Curve("CurveMarkFade"), OpacityProperty, 1.0, 0.0, flash + rise),
            Grow(fade, Curve("CurveMarkFade"), 1.1, 1.6, flash + rise));
    }

    // The glow is a dot at the waves' crossing, (120, 120) in the mark's box,
    // grown about its centre.
    Task Grow(TimeSpan duration, Easing easing, double from, double to, TimeSpan delay)
    {
        const double dot = 36, centre = 120;
        return Task.WhenAll(
            Run(glow, duration, easing, WidthProperty, dot * from, dot * to, delay),
            Run(glow, duration, easing, HeightProperty, dot * from, dot * to, delay),
            Run(glow, duration, easing, Canvas.LeftProperty, centre - dot * from / 2, centre - dot * to / 2, delay),
            Run(glow, duration, easing, Canvas.TopProperty, centre - dot * from / 2, centre - dot * to / 2, delay));
    }

    // Land flies the mark onto target, the first screen's mark, while the
    // backdrop fades; with no target showing, or less motion, it only fades.
    public async void Land(Control? target)
    {
        if (!IsVisible)
        {
            return;
        }
        var move = Time("MotionMove");
        var swap = Time("MotionSwap");
        if (!Motion.Reduced && target is { IsEffectivelyVisible: true } && target.TranslatePoint(default, this) is { } at)
        {
            var ease = Curve("CurveMarkDraw");
            // Placed by its margin from here on, so the flight is two plain animations.
            var from = new Thickness(mark.Bounds.X, mark.Bounds.Y, 0, 0);
            mark.HorizontalAlignment = HorizontalAlignment.Left;
            mark.VerticalAlignment = VerticalAlignment.Top;
            mark.Margin = from;
            await Task.WhenAll(
                Run(mark, move, ease, MarginProperty, from, new Thickness(at.X, at.Y, 0, 0)),
                Run(mark, move, ease, WidthProperty, mark.Bounds.Width, target.Bounds.Width),
                Run(mark, move, ease, HeightProperty, mark.Bounds.Height, target.Bounds.Height),
                Run(backdrop, move, ease, OpacityProperty, 1.0, 0.0));
        }
        else
        {
            await Run(this, swap, new LinearEasing(), OpacityProperty, 1.0, 0.0);
        }
        IsVisible = false;
    }

    static Task Run(Visual target, TimeSpan duration, Easing easing, AvaloniaProperty property, object from, object to, TimeSpan delay = default) =>
        new Animation
        {
            Duration = duration,
            Delay = delay,
            Easing = easing,
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(property, from) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(property, to) } },
            },
        }.RunAsync(target);

    TimeSpan Time(string key) => (TimeSpan)this.FindResource(key)!;

    Easing Curve(string key) => (Easing)this.FindResource(key)!;
}
