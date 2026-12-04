using Avalonia.Controls;

namespace Xenon;

// Glowing is what the orb shows: nothing, listening, or a turn running.
enum Glowing
{
    Idle,
    Hearing,
    Working,
}

sealed partial class Orb : Viewbox
{
    public Orb() => InitializeComponent();

    // Show glows steady while listening and breathes while working; with
    // less motion, it holds still.
    public void Show(Glowing glowing)
    {
        var breathing = glowing == Glowing.Working && !Motion.Reduced;
        mark.Opacity = glowing == Glowing.Idle ? 0.5 : 1;
        glow.Opacity = glowing == Glowing.Idle || breathing ? 0 : 0.6;
        glow.Classes.Set("hearing", glowing == Glowing.Hearing);
        glow.Classes.Set("breathing", breathing);
    }
}
