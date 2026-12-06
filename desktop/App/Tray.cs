using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Xenon;

sealed class Tray
{
    readonly Node node;
    readonly TrayIcon icon;
    readonly NativeMenuItem status = new();
    readonly NativeMenuItem stop = new();
    readonly NativeMenuItem showing = new() { IsEnabled = false };
    readonly NativeMenuItem stopShowing = new(Words.Share.StopShowing);
    readonly NativeMenuItem controlled = new() { IsEnabled = false };
    readonly NativeMenuItem stopControl = new(Words.Common.Stop);
    readonly Screens screens;
    readonly Dictionary<string, string> titles = []; // each chat's title, from Go's list
    string? answering; // the chat whose turn is running

    public Tray(Node node, Screens screens, Action open, Action ask, Action newChat, Action quit)
    {
        this.node = node;
        this.screens = screens;
        // Who sees or controls this computer always shows, with the way to end it.
        OnClick(stopShowing, () => _ = screens.StopShowing());
        OnClick(stopControl, () => _ = screens.StopControl());
        var openItem = new NativeMenuItem(Words.App.Open);
        OnClick(openItem, open);
        var askItem = new NativeMenuItem(Words.Chat.AskLabel);
        OnClick(askItem, ask);
        var newChatItem = new NativeMenuItem(Words.Chat.New);
        OnClick(newChatItem, newChat);
        var quitItem = new NativeMenuItem(Words.App.Quit);
        OnClick(quitItem, quit);
        OnClick(status, open);
        OnClick(stop, Stop);
        icon = new TrayIcon
        {
            Icon = new WindowIcon(typeof(Tray).Assembly.GetManifestResourceStream("tray-icon.png")!),
            Menu = [status, showing, stopShowing, controlled, stopControl, openItem, askItem, newChatItem, stop, new NativeMenuItemSeparator(), quitItem],
        };
        icon.Clicked += (_, _) => open();
        TrayIcon.SetIcons(Application.Current!, [icon]);
        node.Changed += ShowStatus;
        node.Changed += ShowScreen;
        screens.Changed += ShowScreen;
        node.Chatted += OnChatted;
        ShowStatus();
        ShowStop();
        ShowScreen();
    }

    // OnClick runs act once the menu has closed: on Windows, a window
    // activated while the menu closes loses the focus to the app before it.
    static void OnClick(NativeMenuItem item, Action act) => item.Click += (_, _) => Dispatcher.UIThread.Post(act);

    // ShowScreen names the devices watching this screen, and the one
    // controlling it; clicking either ends it.
    void ShowScreen()
    {
        showing.IsVisible = stopShowing.IsVisible = screens.Watchers.Length > 0;
        showing.Header = Words.Share.ShowingComputer(string.Join(", ", screens.Watchers));
        controlled.IsVisible = stopControl.IsVisible = node.ControlledBy != null;
        controlled.Header = Words.Control.ControlledBy(node.Shown(node.ControlledBy ?? ""));
    }

    // Same order as Joining.ShowNetwork, so the tray and the window agree.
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

    void Stop() => Safe.Run(StopAnswer);

    async Task StopAnswer()
    {
        if (answering is not { } chat || node.Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            await xenon.CallAsync<JsonElement>("stop", new { chat });
        }
        catch (InvalidOperationException failure)
        {
            Dialog.Tell(Words.Chat.StopFailed(failure.Message));
        }
    }
}
