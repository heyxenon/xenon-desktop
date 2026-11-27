using System.Text.Json;
using Avalonia;
using Avalonia.Controls;

namespace Xenon;

sealed class Tray
{
    readonly Node node;
    readonly TrayIcon icon;
    readonly NativeMenuItem status = new();
    readonly NativeMenuItem stop = new();
    readonly Dictionary<string, string> titles = []; // each chat's title, from Go's list
    string? answering; // the chat whose turn is running

    public Tray(Node node, Action open, Action ask, Action newChat, Action quit)
    {
        this.node = node;
        var openItem = new NativeMenuItem(Words.App.Open);
        openItem.Click += (_, _) => open();
        var askItem = new NativeMenuItem(Words.Chat.AskLabel);
        askItem.Click += (_, _) => ask();
        var newChatItem = new NativeMenuItem(Words.Chat.New);
        newChatItem.Click += (_, _) => newChat();
        var quitItem = new NativeMenuItem(Words.App.Quit);
        quitItem.Click += (_, _) => quit();
        status.Click += (_, _) => open();
        stop.Click += (_, _) => Stop();
        icon = new TrayIcon
        {
            Icon = new WindowIcon(typeof(Tray).Assembly.GetManifestResourceStream("tray-icon.png")!),
            Menu = [status, openItem, askItem, newChatItem, stop, new NativeMenuItemSeparator(), quitItem],
        };
        icon.Clicked += (_, _) => open();
        TrayIcon.SetIcons(Application.Current!, [icon]);
        node.Changed += ShowStatus;
        node.Chatted += OnChatted;
        ShowStatus();
        ShowStop();
    }

    // Same order as Onboarding.ShowNetwork, so the tray and the window agree.
    void ShowStatus()
    {
        string? line = null;
        if (node.Error != null)
        {
            line = Words.Join.Couldnt;
        }
        else if (node.Link != null)
        {
            line = Words.Join.SignInToJoin;
        }
        else if (node.Name == null)
        {
            line = Words.Join.Joining;
        }
        status.Header = line;
        status.IsVisible = line != null;
        icon.ToolTipText = line ?? Words.App.Name;
    }

    void OnChatted(string topic, JsonElement body)
    {
        if (topic == "chats")
        {
            foreach (var chat in body.Deserialize<Chat[]>(GoJson.Options)!)
            {
                titles[chat.Id] = chat.Name;
            }
        }
        else if (topic == "turn")
        {
            var turn = body.Deserialize<Turn>(GoJson.Options)!;
            if (turn.Running)
            {
                answering = turn.Chat;
            }
            else if (answering == turn.Chat)
            {
                answering = null;
            }
        }
        ShowStop();
    }

    void ShowStop()
    {
        stop.IsVisible = answering != null;
        stop.Header = Words.Chat.StopTitle(answering != null && titles.TryGetValue(answering, out var title) ? title : Words.Chat.New);
    }

    // A failed stop needs no message: the chat shows how the turn went on.
    async void Stop()
    {
        if (answering is not { } chat || node.Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            await Task.Run(() => xenon.Call<JsonElement>("stop", new { chat }));
        }
        catch (InvalidOperationException)
        {
        }
    }
}
