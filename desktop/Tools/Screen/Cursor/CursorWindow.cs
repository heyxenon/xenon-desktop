using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;

namespace Xenon;

// CursorWindow is a see-through window over the screen xenon acts on that never takes a click or the focus.
sealed partial class CursorWindow : Window
{
    public CursorView View { get; } = new();

    // covered is in screen pixels; scaling is that screen's pixels per unit.
    PixelRect covered;
    double scaling = 1;
    bool animating;

    public CursorWindow()
    {
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        Content = View;
        MakeClickThrough();
        Cover(Screens.Primary);
    }

    // Screen readers, and xenon's own screen tools, which read windows the same way, shouldn't see the cursor.
    protected override AutomationPeer OnCreateAutomationPeer() => new NoneAutomationPeer(this);

    // SeeThrough is false under X11 without a compositor, where the window would cover the screen in black.
    public bool SeeThrough => ActualTransparencyLevel == WindowTransparencyLevel.Transparent;

    // MoveOver covers the screen that holds the point; the dot can't glide in from another screen, so it starts afresh.
    public void MoveOver((int X, int Y) at)
    {
        var screen = Screens.ScreenFromPoint(new PixelPoint(at.X, at.Y));
        if (screen != null && screen.Bounds != covered)
        {
            Cover(screen);
            View.Forget();
        }
    }

    void Cover(Screen? screen)
    {
        if (screen == null)
        {
            return;
        }
        covered = screen.Bounds;
        scaling = screen.Scaling;
        Position = covered.Position;
        Width = covered.Width / scaling;
        Height = covered.Height / scaling;
    }

    public Point ToView((int X, int Y) at) => new((at.X - covered.X) / scaling, (at.Y - covered.Y) / scaling);

    // Appear shows the window on top and redraws it every frame until the cursor has faded.
    public void Appear()
    {
        if (!IsVisible)
        {
            Show();
        }
        Raise();
        if (!animating)
        {
            animating = true;
            RequestAnimationFrame(NextFrame);
        }
    }

    void NextFrame(TimeSpan _)
    {
        View.InvalidateVisual();
        if (View.Showing)
        {
            RequestAnimationFrame(NextFrame);
            return;
        }
        animating = false;
        Hide();
    }
}
