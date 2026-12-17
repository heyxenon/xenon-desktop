using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Xenon;

// CursorView draws the frame, the latest effect and the dot, from the clock so a late frame still draws the right moment.
sealed class CursorView : Control
{
    static readonly Stopwatch clock = Stopwatch.StartNew();

    sealed record Glide(Point From, Point To, TimeSpan Start, TimeSpan Length)
    {
        public Point At(TimeSpan now)
        {
            if (Length <= TimeSpan.Zero || now >= Start + Length)
            {
                return To;
            }
            var eased = CursorLook.Ease.Ease(Math.Max(0, (now - Start) / Length));
            return From + (To - From) * eased;
        }
    }

    Glide? glide;
    Effect? effect;
    // resting is where the dot faded, so the next glide starts from there.
    Point? resting;
    TimeSpan frameShownAt;
    TimeSpan dotShownAt;
    // fadeAt is null before the first action.
    TimeSpan? fadeAt;

    public static TimeSpan Now => clock.Elapsed;

    public bool ReduceMotion { get; set; }

    // Blends is false where nothing see-through can show, which leaves out the halo and the glow.
    public bool Blends { get; set; } = true;

    public bool Showing => fadeAt is { } fading && Now < fading + CursorLook.FadeOut;

    public Point? Dot => Showing ? DotAt(Now) : null;

    // GlideTo returns how long the glide takes; the first dot, and every dot under Reduce Motion, fades in at the spot instead.
    public TimeSpan GlideTo(Point spot)
    {
        var now = Now;
        Wake(now);
        var shown = DotAt(now);
        var from = shown ?? resting;
        if (shown == null || ReduceMotion)
        {
            dotShownAt = now;
        }
        var length = TimeSpan.Zero;
        if (from != null && !ReduceMotion)
        {
            length = CursorLook.GlideTime(Point.Distance(from.Value, spot));
        }
        glide = new Glide(from ?? spot, spot, now, length);
        effect = null;
        // A glide whose effect never plays still fades.
        fadeAt = now + length + CursorLook.Idle;
        return length;
    }

    public void Play(Effect played)
    {
        Wake(Now);
        effect = played;
        var after = played.End + CursorLook.Idle;
        if (after > fadeAt)
        {
            fadeAt = after;
        }
    }

    public void Forget()
    {
        glide = null;
        effect = null;
        resting = null;
    }

    // Wake brings back the frame of a faded cursor; a key press needs no dot.
    void Wake(TimeSpan now)
    {
        if (Showing)
        {
            return;
        }
        frameShownAt = now;
        fadeAt = now + CursorLook.Idle;
        resting = DotAt(now) ?? resting;
        glide = null;
        effect = null;
    }

    Point? DotAt(TimeSpan now)
    {
        if (effect != null && now >= effect.Start && effect.DotAt(now, ReduceMotion) is { } moved)
        {
            return moved;
        }
        return glide?.At(now);
    }

    public override void Render(DrawingContext context)
    {
        if (!Showing)
        {
            return;
        }
        var now = Now;
        var fading = Fading(now);
        using (context.PushOpacity(FadingIn(now - frameShownAt) * fading))
        {
            DrawFrame(context, new Rect(Bounds.Size), Blends);
        }
        if (effect != null && now >= effect.Start)
        {
            using (context.PushOpacity(fading))
            {
                effect.Draw(context, now, ReduceMotion);
            }
        }
        if (DotAt(now) is { } dot)
        {
            using (context.PushOpacity(FadingIn(now - dotShownAt) * fading))
            {
                if (Blends)
                {
                    DrawHalo(context, dot);
                }
                DrawDot(context, dot, CursorLook.DotRadius);
            }
        }
    }

    double Fading(TimeSpan now)
    {
        var faded = now - fadeAt!.Value;
        if (faded <= TimeSpan.Zero)
        {
            return 1;
        }
        return Math.Max(0, 1 - faded / CursorLook.FadeOut);
    }

    static double FadingIn(TimeSpan shown) => Math.Clamp(shown / CursorLook.Appear, 0, 1);

    static void DrawFrame(DrawingContext context, Rect screen, bool glows)
    {
        var line = new Pen(new SolidColorBrush(CursorLook.Accent, CursorLook.FrameOpacity), CursorLook.FrameWidth);
        var edges = new RoundedRect(screen.Deflate(CursorLook.FrameWidth / 2));
        if (!glows)
        {
            context.DrawRectangle(null, line, edges);
            return;
        }
        var glow = new BoxShadow
        {
            IsInset = true,
            Blur = CursorLook.GlowDepth,
            Color = WithOpacity(CursorLook.Accent, CursorLook.GlowOpacity),
        };
        context.DrawRectangle(null, line, edges, new BoxShadows(glow));
    }

    static void DrawHalo(DrawingContext context, Point dot)
    {
        var light = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(WithOpacity(CursorLook.Accent, CursorLook.HaloOpacity), 0),
                new GradientStop(Colors.Transparent, 1),
            },
        };
        context.DrawEllipse(light, null, dot, CursorLook.HaloRadius, CursorLook.HaloRadius);
    }

    static Color WithOpacity(Color color, double opacity) => new((byte)(255 * opacity), color.R, color.G, color.B);

    // The white rim shows the dot on any background.
    public static void DrawDot(DrawingContext context, Point centre, double radius)
    {
        var rim = new Pen(new SolidColorBrush(CursorLook.Rim), CursorLook.RimWidth);
        context.DrawEllipse(new SolidColorBrush(CursorLook.Accent), rim, centre, radius, radius);
    }
}
