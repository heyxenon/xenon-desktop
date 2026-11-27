using Avalonia.Animation.Easings;
using Avalonia.Media;

namespace Xenon;

// CursorLook holds the cursor's sizes, in device-independent pixels, and timings, the same numbers Android and the Mac use.
static class CursorLook
{
    // One set of colours for light and dark, since the cursor is drawn over other apps.
    public static readonly Color Accent = Color.Parse("#5B8CFF");
    public static readonly Color Rim = Color.Parse("#FFFFFF");
    public static readonly Color Chip = Color.Parse("#EB1E1F23");
    public static readonly Color ChipText = Color.Parse("#E8E9ED");

    public const double DotRadius = 8;
    public const double RimWidth = 2;
    public const double HaloRadius = 20;
    public const double HaloOpacity = 0.35;

    public const double RippleFrom = 8;
    public const double RippleTo = 32;
    public const double RippleWidth = 3;

    public const double TrailWidth = 4;
    public const double TrailOpacity = 0.6;

    public const double PinchDotRadius = 6;
    public const double PinchNear = 12;
    public const double PinchFar = 48;

    // The chevrons start ArrowStart from the dot's centre so the dot doesn't hide them.
    public const double ArrowStart = 20;
    public const double ArrowWidth = 12;
    public const double ArrowHeight = 6;
    public const double ArrowStroke = 3;
    public const double ArrowGap = 8;
    public const double ArrowTravel = 16;

    public const double ChipHeight = 24;
    public const double ChipPadding = 8;
    public const double ChipRadius = 8;
    public const double ChipTextSize = 13;
    public const double ChipOffset = 12;
    public const double CaretWidth = 2;
    public const double CaretHeight = 14;

    public const double FrameWidth = 3;
    public const double FrameOpacity = 0.8;
    public const double GlowDepth = 24;
    public const double GlowOpacity = 0.3;

    public static readonly Easing Ease = new SplineEasing(0.2, 0, 0, 1);

    // Longer glides take longer, so the eye can follow them.
    public static readonly TimeSpan ShortestGlide = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan LongestGlide = TimeSpan.FromMilliseconds(400);
    public const double GlideMillisecondsPerUnit = 0.25;

    public static readonly TimeSpan Appear = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan RippleTime = TimeSpan.FromMilliseconds(400);
    public static readonly TimeSpan ArrowsTime = TimeSpan.FromMilliseconds(400);
    public static readonly TimeSpan ZoomTime = TimeSpan.FromMilliseconds(400);
    public static readonly TimeSpan GestureFade = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan ChipIn = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan ChipStay = TimeSpan.FromMilliseconds(800);
    public static readonly TimeSpan ChipOut = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan CaretBlink = TimeSpan.FromMilliseconds(400);

    public static readonly TimeSpan Idle = TimeSpan.FromMilliseconds(1000);
    public static readonly TimeSpan FadeOut = TimeSpan.FromMilliseconds(380);

    // GlideTime is how long a glide over distance takes; less than a unit away, there's nothing to glide.
    public static TimeSpan GlideTime(double distance)
    {
        if (distance < 1)
        {
            return TimeSpan.Zero;
        }
        var glide = ShortestGlide + TimeSpan.FromMilliseconds(distance * GlideMillisecondsPerUnit);
        return glide < LongestGlide ? glide : LongestGlide;
    }
}
