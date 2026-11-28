namespace Xenon;

// ScreenWindows are the windows watching opens: a watch window per screen,
// and why this screen can't be shared when it can't.
static class ScreenWindows
{
    // Attach opens a watch window for each screen watched, and says why this
    // screen can't be shared when it can't.
    public static void Attach(Screens screens)
    {
        screens.Opened += screen => new WatchWindow(screen).Show();
        screens.Failed += why => Dialog.Tell(GoJson.Say(why));
    }
}
