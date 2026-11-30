using CommunityToolkit.WinUI.Notifications;

namespace Xenon;

// On Windows, notices are toasts. Each button and the reply carry the plugin
// in their arguments, so an answer needs nothing kept here.
static partial class Notices
{
    // A toast always takes a reply box.
    public static bool CanReply => true;

    // Listening starts with the first notice, on the UI thread, so only once.
    static bool listening;

    public static void Show(Node node, Notice notice)
    {
        if (!listening)
        {
            listening = true;
            ToastNotificationManagerCompat.OnActivated += activated => Activated(node, activated);
        }
        // Buttons take the toast's own arguments, and add theirs.
        var toast = new ToastContentBuilder().AddArgument("plugin", notice.Plugin ?? "").AddText(notice.Title).AddText(notice.Text);
        foreach (var label in notice.Buttons ?? [])
        {
            toast.AddButton(new ToastButton().SetContent(label).AddArgument("button", label));
        }
        if (notice.Reply != null)
        {
            toast.AddInputTextBox("text", notice.Reply);
            toast.AddButton(new ToastButton().SetContent(Words.Plugins.Reply).AddArgument("reply").SetTextBoxId("text"));
        }
        toast.Show();
    }

    // Activated answers a button or a reply; a click on the toast itself answers nothing.
    static void Activated(Node node, ToastNotificationActivatedEventArgsCompat activated)
    {
        var arguments = ToastArguments.Parse(activated.Argument);
        arguments.TryGetValue("plugin", out var plugin);
        if (arguments.TryGetValue("button", out var button))
        {
            Answer(node, plugin, button, null);
        }
        else if (arguments.Contains("reply") && activated.UserInput.TryGetValue("text", out var text))
        {
            Answer(node, plugin, null, text as string);
        }
    }
}
