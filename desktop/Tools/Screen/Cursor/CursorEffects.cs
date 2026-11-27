using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace Xenon;

// An Effect is what the cursor shows it does, drawn from the time alone so a late frame still draws the right moment.
abstract record Effect(TimeSpan Start, TimeSpan Length)
{
    public TimeSpan End => Start + Length;

    // DotAt is where the effect has moved the dot, for one that moves it.
    public virtual Point? DotAt(TimeSpan now, bool reduceMotion) => null;

    public abstract void Draw(DrawingContext context, TimeSpan now, bool reduceMotion);

    protected double Progress(TimeSpan now, TimeSpan span)
    {
        if (span <= TimeSpan.Zero)
        {
            return 1;
        }
        return Math.Clamp((now - Start) / span, 0, 1);
    }

    // FadeAfter is 1 until the effect has been shown for shown, then falls to 0 over fade.
    protected double FadeAfter(TimeSpan now, TimeSpan shown, TimeSpan fade)
    {
        var fading = now - Start - shown;
        if (fading <= TimeSpan.Zero)
        {
            return 1;
        }
        return Math.Max(0, 1 - fading / fade);
    }

    protected static IBrush Paint(Color color, double opacity) => new SolidColorBrush(color, opacity);
}

// Ripple is a click's ring; it lasts as long as a long press, so the cursor stays up while the button is down.
sealed record Ripple(Point At, TimeSpan Start, TimeSpan Held) : Effect(Start, Held > CursorLook.RippleTime ? Held : CursorLook.RippleTime)
{
    public override void Draw(DrawingContext context, TimeSpan now, bool reduceMotion)
    {
        var progress = Progress(now, CursorLook.RippleTime);
        var grown = reduceMotion ? 1 : CursorLook.Ease.Ease(progress);
        var radius = CursorLook.RippleFrom + (CursorLook.RippleTo - CursorLook.RippleFrom) * grown;
        var ring = new Pen(Paint(CursorLook.Accent, 1 - progress), CursorLook.RippleWidth);
        context.DrawEllipse(null, ring, At, radius, radius);
    }
}

// Trail moves the dot at the drag's own steady pace, as the pointer moves, leaving a line that then fades.
sealed record Trail(Point From, Point To, TimeSpan Start, TimeSpan Moving) : Effect(Start, Moving + CursorLook.GestureFade)
{
    public override Point? DotAt(TimeSpan now, bool reduceMotion) => Head(now, reduceMotion);

    public override void Draw(DrawingContext context, TimeSpan now, bool reduceMotion)
    {
        var opacity = CursorLook.TrailOpacity * FadeAfter(now, Moving, CursorLook.GestureFade);
        var line = new Pen(Paint(CursorLook.Accent, opacity), CursorLook.TrailWidth, lineCap: PenLineCap.Round);
        context.DrawLine(line, From, Head(now, reduceMotion));
    }

    Point Head(TimeSpan now, bool reduceMotion)
    {
        if (reduceMotion)
        {
            return To;
        }
        return From + (To - From) * Progress(now, Moving);
    }
}

// PinchDots are two fingers either side of the dot that spread apart to zoom in or close to zoom out.
sealed record PinchDots(Point At, bool Spread, TimeSpan Start, TimeSpan Moving) : Effect(Start, Moving + CursorLook.GestureFade)
{
    public override void Draw(DrawingContext context, TimeSpan now, bool reduceMotion)
    {
        var part = reduceMotion ? 1 : Progress(now, Moving);
        var travel = (CursorLook.PinchFar - CursorLook.PinchNear) * part;
        var apart = Spread ? CursorLook.PinchNear + travel : CursorLook.PinchFar - travel;
        using (context.PushOpacity(FadeAfter(now, Moving, CursorLook.GestureFade)))
        {
            CursorView.DrawDot(context, At + new Point(-apart, 0), CursorLook.PinchDotRadius);
            CursorView.DrawDot(context, At + new Point(apart, 0), CursorLook.PinchDotRadius);
        }
    }
}

// Arrows are two chevrons that slide the way a scroll goes as they fade.
sealed record Arrows(Point At, string Direction, TimeSpan Start) : Effect(Start, CursorLook.ArrowsTime)
{
    public override void Draw(DrawingContext context, TimeSpan now, bool reduceMotion)
    {
        var progress = Progress(now, Length);
        var travel = reduceMotion ? 0 : CursorLook.ArrowTravel * CursorLook.Ease.Ease(progress);
        // The chevrons are drawn pointing up, then turned to the scroll's direction.
        var away = CursorLook.ArrowStart + travel;
        var turn = Matrix.CreateTranslation(0, -away) * Matrix.CreateRotation(Angle()) * Matrix.CreateTranslation(At.X, At.Y);
        var line = new Pen(Paint(CursorLook.Accent, 1 - progress), CursorLook.ArrowStroke, lineCap: PenLineCap.Round);
        using (context.PushTransform(turn))
        {
            DrawChevron(context, line, -CursorLook.ArrowGap / 2);
            DrawChevron(context, line, CursorLook.ArrowGap / 2);
        }
    }

    double Angle() => Direction switch
    {
        "right" => Math.PI / 2,
        "down" => Math.PI,
        "left" => -Math.PI / 2,
        _ => 0,
    };

    static void DrawChevron(DrawingContext context, IPen line, double down)
    {
        var tip = new Point(0, down - CursorLook.ArrowHeight / 2);
        var left = new Point(-CursorLook.ArrowWidth / 2, down + CursorLook.ArrowHeight / 2);
        var right = new Point(CursorLook.ArrowWidth / 2, down + CursorLook.ArrowHeight / 2);
        context.DrawLine(line, left, tip);
        context.DrawLine(line, tip, right);
    }
}

// Chip names the key xenon presses, or blinks a caret while it types, since the typed text may be a password.
sealed record Chip(Rect Box, FormattedText? Text, TimeSpan Start) : Effect(Start, CursorLook.ChipIn + CursorLook.ChipStay + CursorLook.ChipOut)
{
    // Beside places the chip below and right of the dot, kept inside area.
    public static Chip Beside(Point dot, string? key, Size area, TimeSpan start)
    {
        FormattedText? text = null;
        var width = CursorLook.CaretWidth;
        if (key != null)
        {
            text = new FormattedText(key, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default), CursorLook.ChipTextSize, Paint(CursorLook.ChipText, 1));
            width = text.Width;
        }
        var size = new Size(width + 2 * CursorLook.ChipPadding, CursorLook.ChipHeight);
        var x = Math.Clamp(dot.X + CursorLook.ChipOffset, 0, Math.Max(0, area.Width - size.Width));
        var y = Math.Clamp(dot.Y + CursorLook.ChipOffset, 0, Math.Max(0, area.Height - size.Height));
        return new Chip(new Rect(new Point(x, y), size), text, start);
    }

    public override void Draw(DrawingContext context, TimeSpan now, bool reduceMotion)
    {
        var shown = Math.Min(Progress(now, CursorLook.ChipIn), FadeAfter(now, CursorLook.ChipIn + CursorLook.ChipStay, CursorLook.ChipOut));
        using (context.PushOpacity(shown))
        {
            context.DrawRectangle(Paint(CursorLook.Chip, 1), null, Box, CursorLook.ChipRadius, CursorLook.ChipRadius);
            if (Text != null)
            {
                context.DrawText(Text, new Point(Box.X + CursorLook.ChipPadding, Box.Center.Y - Text.Height / 2));
            }
            else if (reduceMotion || CaretOn(now))
            {
                var caret = new Rect(Box.X + CursorLook.ChipPadding, Box.Center.Y - CursorLook.CaretHeight / 2, CursorLook.CaretWidth, CursorLook.CaretHeight);
                context.DrawRectangle(Paint(CursorLook.ChipText, 1), null, caret);
            }
        }
    }

    bool CaretOn(TimeSpan now) => (int)((now - Start) / CursorLook.CaretBlink) % 2 == 0;
}
