using CommunityToolkit.WinUI.Notifications;
using Windows.UI.Notifications;

namespace Xenon;

// On Windows, notices are toasts. Each button and the reply carry the plugin
// and the notice's ID in their arguments, so an answer needs nothing kept here.
static partial class Notices
{
    // A toast always takes a reply box.
    public static bool CanReply => true;

    // Listening starts with the first notice, on the UI thread, so only once.
    static bool listening;

    // Show answers false when the person turned notifications off, for xenon or for every app.
    public static Task<bool> Show(Node node, Notice notice)
    {
        if (ToastNotificationManagerCompat.CreateToastNotifier().Setting != NotificationSetting.Enabled)
        {
            return Task.FromResult(false);
        }
        if (!listening)
        {
            listening = true;
            ToastNotificationManagerCompat.OnActivated += activated => Activated(node, activated);
        }
        // Buttons take the toast's own arguments, and add theirs.
        var toast = new ToastContentBuilder()
            .AddArgument("plugin", notice.Plugin ?? "")
            .AddArgument("notice", notice.Id)
            .AddText(GoJson.Say(notice.Title))
            .AddText(GoJson.Say(notice.Text));
        foreach (var label in notice.Buttons ?? [])
        {
            toast.AddButton(new ToastButton().SetContent(GoJson.Say(label)).AddArgument("button", label));
        }
        if (notice.Reply != null)
        {
            toast.AddInputTextBox("text", GoJson.Say(notice.Reply));
            toast.AddButton(new ToastButton().SetContent(Words.Plugins.Reply).AddArgument("reply").SetTextBoxId("text"));
        }
        toast.Show();
        return Task.FromResult(true);
    }

    // Activated answers a button or a reply; a click on the toast itself answers nothing.
    static void Activated(Node node, ToastNotificationActivatedEventArgsCompat activated)
    {
        var arguments = ToastArguments.Parse(activated.Argument);
        arguments.TryGetValue("plugin", out var plugin);
        if (!arguments.TryGetValue("notice", out var notice))
        {
            return;
        }
        if (arguments.TryGetValue("button", out var button))
        {
            Answer(node, plugin, notice, button, null);
        }
        else if (arguments.Contains("reply") && activated.UserInput.TryGetValue("text", out var text))
        {
            Answer(node, plugin, notice, null, text as string);
        }
    }
}
