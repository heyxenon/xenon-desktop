using System.Collections.Concurrent;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// Notices posts each notice as a desktop notification, with an action for
// each button and, where the server takes one, a reply box. Without a
// notification server, xenon shows the notice in its own window.
static class Notices
{
    // Reply is the action key of KDE's inline reply, whose text comes in NotificationReplied.
    const string reply = "inline-reply";

    // The notices posted and not yet answered or closed, by the server's ID.
    static readonly ConcurrentDictionary<uint, Notice> posted = new();

    // Server is made on the first notice, on the UI thread, so only once.
    static Task<(Notifications Server, bool Replies)>? server;

    public static async void Show(Node node, Notice notice)
    {
        try
        {
            server ??= Connect(node);
            var (notifications, replies) = await server;
            var actions = (notice.Buttons ?? []).SelectMany((label, i) => new[] { i.ToString(), label }).ToList();
            var hints = new Dictionary<string, VariantValue>();
            if (notice.Reply != null && replies)
            {
                actions.AddRange([reply, Words.Plugins.Reply]);
                hints["x-kde-reply-placeholder-text"] = notice.Reply;
            }
            // Xenon's name as the app's keeps Heard from taking it for another app's notice.
            var id = await notifications.NotifyAsync(Words.App.Name, 0, "", notice.Title, notice.Text, [.. actions], hints, -1);
            posted[id] = notice;
        }
        catch (DBusExceptionBase)
        {
            server = null; // a server may come later
            NoticeWindows.Show(node, notice);
        }
    }

    static async Task<(Notifications, bool)> Connect(Node node)
    {
        var notifications = new DBusService(DBusConnection.Session, "org.freedesktop.Notifications").CreateNotifications("/org/freedesktop/Notifications");
        var replies = (await notifications.GetCapabilitiesAsync()).Contains(reply);
        await notifications.WatchActionInvokedAsync(invoked => Pressed(node, invoked.Id, invoked.ActionKey), emitOnCapturedContext: false);
        await notifications.WatchNotificationRepliedAsync(replied =>
        {
            if (posted.TryRemove(replied.Id, out var notice))
            {
                notice.Answer(node, null, replied.Text);
            }
        }, emitOnCapturedContext: false);
        await notifications.WatchNotificationClosedAsync(closed => posted.TryRemove(closed.Id, out _), emitOnCapturedContext: false);
        return (notifications, replies);
    }

    // Pressed answers with the label of the button pressed; the server's own
    // keys, such as "default" for a click on the notice, answer nothing.
    static void Pressed(Node node, uint id, string key)
    {
        if (int.TryParse(key, out var i) && posted.TryRemove(id, out var notice) && notice.Buttons is { } labels && i < labels.Length)
        {
            notice.Answer(node, labels[i], null);
        }
    }
}
