using Avalonia.Controls;

namespace Xenon;

// ScreenWindows are the windows sharing and watching open: a watch window
// per screen, and the questions asked before this computer is controlled
// or shown.
static class ScreenWindows
{
    // Attach opens a watch window for each screen watched, asks the
    // person before a device controls this computer or sees its screen, and
    // says why this screen can't be shared.
    public static void Attach(Screens screens)
    {
        var asking = new Dictionary<string, Window>();
        screens.Opened += screen => new WatchWindow(screen).Show();
        screens.ControlAsked += async device =>
        {
            var (answer, question) = Question.Ask($"{device} wants to control this computer. It can move the pointer, click and type here.", "Don't allow", $"Always allow {device}", "Allow");
            asking[device] = question;
            var chosen = await answer;
            if (asking.Remove(device))
            {
                await screens.Answer(device, allow: chosen > 0, always: chosen == 1);
            }
        };
        screens.ControlUnasked += device =>
        {
            if (asking.Remove(device, out var question))
            {
                question.Close();
            }
        };
        screens.Failed += why => Question.Ask(why, "Close");
        Tools.AllowScreen = async () => await Question.Ask("Show this computer's screen on your other devices?", "Don't allow", "Allow").Answer == 1;
    }
}
