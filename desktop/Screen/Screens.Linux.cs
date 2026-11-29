namespace Xenon;

partial class Screens
{
    // Area is the screen in the pixels input uses: the portal's stream on
    // Wayland, else the X screen.
    public static async Task<Box> Area() => Portal.OnWayland ? await ScreenStream.Area() : X11.Screen();

    // CanPress says input works here now without asking: always under X, and
    // on Wayland once the person allowed the portal's session.
    static bool CanPress => !Portal.OnWayland || RemoteSession.Allowed;
}
