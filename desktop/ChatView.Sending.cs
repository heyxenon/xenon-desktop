using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Xenon;

sealed partial class ChatView
{
    (string? Chat, string Text, string Id)? unsent; // the last message that failed to send
    bool startingChat; // a new chat's first message is on its way

    // Holds back a second message until the first has created the chat, or it
    // would start a chat of its own.
    bool StartingChat => Id == null && startingChat;

    // Avalonia's Key is spelled out because the screen tools have a Key too.
    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.Enter && e.Source == input && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            SendBox();
        }
        else if (e.Key == Avalonia.Input.Key.Escape && Running)
        {
            e.Handled = true;
            Stop();
        }
    }

    void OnSend(object? sender, RoutedEventArgs e) => SendBox();

    void OnStop(object? sender, RoutedEventArgs e) => Stop();

    async void SendBox()
    {
        var text = input.Text?.Trim();
        if (string.IsNullOrEmpty(text) || StartingChat || !node.HasModel)
        {
            return;
        }
        var at = opened;
        input.Text = "";
        var why = await Send(text);
        if (why != null && at == opened)
        {
            trouble = (Words.Chat.SendFailedKept, why);
            if (string.IsNullOrEmpty(input.Text))
            {
                input.Text = text;
            }
            Show();
        }
    }

    async void OnContinue(object? sender, RoutedEventArgs e)
    {
        var at = opened;
        var chat = continueIn;
        continueIn = null;
        Show();
        var why = await Send(Words.Chat.ContinueMessage);
        if (why != null && at == opened)
        {
            continueIn = chat;
            trouble = (Words.Chat.ContinueFailed, why);
            Show();
        }
    }

    // Returns why it failed, or null. It can take about 20 seconds to reach the
    // device that runs the chat, so the message shows as sending until then.
    async Task<string?> Send(string text)
    {
        var to = Id;
        var at = opened;
        var message = MessageId(to, text);
        var pending = new Waiting(message, text, Words.Chat.Sending, CanTakeBack: false);
        sending.Add(pending);
        startingChat = to == null;
        trouble = null;
        ShowWaiting();
        Show();
        try
        {
            var sent = await Task.Run(() => xenon.Call<Sent>("send", new { chat = to ?? "", text, message }));
            unsent = null;
            if (to == null && at == opened)
            {
                await Adopt(sent.Chat);
            }
            return null;
        }
        catch (InvalidOperationException e)
        {
            unsent = (to, text, message);
            return e.Message;
        }
        finally
        {
            if (to == null)
            {
                startingChat = false;
            }
            sending.Remove(pending);
            ShowWaiting();
            Show();
        }
    }

    // Reuses the ID of the same text that just failed to reach the same chat,
    // so Go won't answer a retry twice.
    string MessageId(string? chat, string text) =>
        unsent is { } failed && failed.Chat == chat && failed.Text == text ? failed.Id : Guid.NewGuid().ToString();

    // Opens the chat that sending just created, loading the events that arrived
    // before its ID.
    async Task Adopt(string chat)
    {
        Id = chat;
        ChatStarted?.Invoke();
        await Load(chat);
    }

    async void Stop()
    {
        if (Id is { } chat)
        {
            await CallInBackground(() => xenon.Call<JsonElement>("stop", new { chat }), Words.Chat.CouldntStop);
        }
    }

    async void OnUnqueue(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is Waiting message && Id is { } chat)
        {
            await CallInBackground(() => xenon.Call<JsonElement>("unqueue", new { chat, message = message.Id }), Words.Chat.CouldntUnqueue);
        }
    }

    // Off the UI thread, since a call may have to reach another device.
    async Task CallInBackground(Action call, string headline)
    {
        var at = opened;
        try
        {
            await Task.Run(call);
        }
        catch (InvalidOperationException e)
        {
            if (at == opened)
            {
                trouble = (headline, e.Message);
                Show();
            }
        }
    }
}
