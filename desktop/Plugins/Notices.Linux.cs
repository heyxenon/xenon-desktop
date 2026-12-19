using System.Collections.Concurrent;
using System.Globalization;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// On Linux, notices go to the desktop's notification server over the session
// bus, with an action for each button and, where the server takes one, KDE's
// inline reply. Without a server, no notice shows.
static partial class Notices
{
    // Reply is the action key of KDE's inline reply, whose text comes in NotificationReplied.
    const string reply = "inline-reply";

    static Notifications Server => new DBusService(DBusConnection.Session, "org.freedesktop.Notifications").CreateNotifications("/org/freedesktop/Notifications");

    // CanReply says whether the server shows a reply box, asked once when Go starts.
    public static bool CanReply => canReply.Value;

    static readonly Lazy<bool> canReply = new(() =>
    {
        try
        {
            return Server.GetCapabilitiesAsync().GetAwaiter().GetResult().Contains(reply);
        }
        catch (DBusExceptionBase)
        {
            return false;
        }
    });

    // The notices posted and not yet answered or closed, by the server's ID.
    static readonly ConcurrentDictionary<uint, Notice> posted = new();

    // Watching starts with the first notice, on the UI thread, so only once.
    static Task? watching;

    // Show answers false when no notification server takes the notice.
    public static async Task<bool> Show(Node node, Notice notice)
    {
        try
        {
            watching ??= Watch(node);
            await watching;
            var actions = (notice.Buttons ?? []).SelectMany((label, i) => new[] { i.ToString(CultureInfo.CurrentCulture), GoJson.Say(label) }).ToList();
            var hints = new Dictionary<string, VariantValue>();
            if (notice.Reply != null && CanReply)
            {
                actions.AddRange([reply, Words.Plugins.Reply]);
                hints["x-kde-reply-placeholder-text"] = GoJson.Say(notice.Reply);
            }
            // Xenon's name as the app's keeps Heard from taking it for another app's notice.
            var id = await Server.NotifyAsync(Words.App.Name, 0, "", GoJson.Say(notice.Title), GoJson.Say(notice.Text), [.. actions], hints, -1);
            posted[id] = notice;
            return true;
        }
        catch (Exception)
        {
            watching = null; // a server may come later
            return false;
        }
    }

    static async Task Watch(Node node)
    {
        await Server.WatchActionInvokedAsync(invoked => Pressed(node, invoked.Id, invoked.ActionKey), emitOnCapturedContext: false);
        await Server.WatchNotificationRepliedAsync(replied =>
        {
            if (posted.TryRemove(replied.Id, out var notice))
            {
                Answer(node, notice.Plugin, notice.Id, null, replied.Text);
            }
        }, emitOnCapturedContext: false);
        await Server.WatchNotificationClosedAsync(closed => posted.TryRemove(closed.Id, out _), emitOnCapturedContext: false);
    }

    // Pressed answers with the label of the button pressed; the server's own
    // keys, such as "default" for a click on the notice, answer nothing.
    static void Pressed(Node node, uint id, string key)
    {
        if (int.TryParse(key, out var i) && posted.TryRemove(id, out var notice) && notice.Buttons is { } labels && i < labels.Length)
        {
            Answer(node, notice.Plugin, notice.Id, labels[i], null);
        }
    }
}
