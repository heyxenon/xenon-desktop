using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Xenon;

// ChatList lists the chats to open, rename or delete one.
sealed partial class ChatList : UserControl
{
    readonly Node node;
    readonly Func<ChatView?> open; // a new Bind replaces the chat view
    Chat[] chats = [];
    bool listing; // set while the list is filled, so its selection isn't a pick
    bool away; // another page shows, so no chat is picked
    string? renaming; // the chat whose title is being edited

    // Picked is raised once the picked chat is open.
    public event Action? Picked;

    // OpenDeleted is raised when the open chat was deleted, here or on another device.
    public event Action? OpenDeleted;

    public ChatList(Node node, Func<ChatView?> open)
    {
        InitializeComponent();
        this.node = node;
        this.open = open;
    }

    public async Task Load(Bind xenon)
    {
        try
        {
            List(await Task.Run(() => xenon.Call<Chat[]>("chats", new { })));
        }
        catch (InvalidOperationException)
        {
            none.Text = Words.Chat.CouldntList;
            none.IsVisible = true;
        }
    }

    public void List(Chat[] listed)
    {
        var openId = open()?.Id;
        var deleted = chats.Any(chat => chat.Id == openId) && !listed.Any(chat => chat.Id == openId);
        chats = listed;
        open()?.KeepTurns(chats);
        none.Text = Words.Chat.None;
        none.IsVisible = chats.Length == 0;
        Refresh();
        if (deleted)
        {
            OpenDeleted?.Invoke();
        }
    }

    // Rebuilding the rows would drop a title being typed, so they wait for it.
    public void Refresh()
    {
        if (renaming == null)
        {
            Fill();
        }
    }

    void Fill()
    {
        list.ItemsSource = chats.Select(listed => new ChatRow(listed, open()?.IsAnswering(listed.Id) == true, listed.Id == renaming)).ToArray();
        Repick();
    }

    // PickOpen picks the open chat, as it shows.
    public void PickOpen()
    {
        away = false;
        Repick();
    }

    // Unpicks the chat while another page shows, so picking even the open one goes back to it.
    public void Unpick()
    {
        away = true;
        Pick(null);
    }

    // A new chat appears in the list once its first message is stored, which
    // can be before or after send returns.
    public void Repick() => Pick(away ? null : Rows()?.FirstOrDefault(row => row.Chat.Id == open()?.Id));

    void Pick(ChatRow? row)
    {
        listing = true;
        list.SelectedItem = row;
        listing = false;
    }

    ChatRow[]? Rows() => list.ItemsSource as ChatRow[];

    void OnPicked(object? sender, SelectionChangedEventArgs e)
    {
        if (!listing && list.SelectedItem is ChatRow picked && open() is { } chat)
        {
            chat.Open(picked.Chat.Id);
            Picked?.Invoke();
        }
    }

    void OnDelete(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ChatRow row)
        {
            Delete(row.Chat);
        }
    }

    void OnListKey(object? sender, KeyEventArgs e)
    {
        if (renaming != null || list.SelectedItem is not ChatRow row)
        {
            return;
        }
        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            Delete(row.Chat);
        }
        else if (e.Key == Key.F2)
        {
            e.Handled = true;
            StartRename(row.Chat);
        }
    }

    void OnRename(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ChatRow row)
        {
            StartRename(row.Chat);
        }
    }

    void StartRename(Chat renamed)
    {
        renaming = renamed.Id;
        Fill();
        Dispatcher.UIThread.Post(FocusTitleBox, DispatcherPriority.Loaded);
    }

    void FocusTitleBox()
    {
        var row = Rows()?.FirstOrDefault(row => row.Renaming);
        if (row != null && list.ContainerFromItem(row)?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } box)
        {
            box.Focus();
            box.SelectAll();
        }
    }

    // Shows any titles that changed while one was being edited.
    void EndRename()
    {
        renaming = null;
        Fill();
    }

    // Only after a rename by keyboard; a click elsewhere keeps its focus.
    void FocusList() => (list.ContainerFromIndex(Math.Max(list.SelectedIndex, 0)) ?? (Control)list).Focus();

    async void OnRenameKey(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: ChatRow row } box)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                var title = box.Text?.Trim() ?? "";
                EndRename();
                FocusList();
                if (title.Length > 0 && title != row.Name)
                {
                    await Rename(row.Chat, title);
                }
                break;
            case Key.Escape:
                e.Handled = true;
                EndRename();
                FocusList();
                break;
            case Key.Up or Key.Down:
                e.Handled = true; // the list would move to another chat
                break;
        }
    }

    // Leaving the box cancels, as Esc does.
    void OnRenameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (renaming != null)
        {
            EndRename();
        }
    }

    // The new title shows once Go's list of chats has it.
    async Task Rename(Chat renamed, string title)
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            await Task.Run(() => xenon.Call<JsonElement>("rename", new { chat = renamed.Id, title }));
        }
        catch (InvalidOperationException failure)
        {
            open()?.Tell(Words.Chat.RenameFailed(failure.Message));
        }
    }

    async void Delete(Chat deleted)
    {
        if (node.Xenon is not { } xenon || TopLevel.GetTopLevel(this) is not Window owner
            || !await Dialog.Ask(owner, Words.Chat.DeleteAsk, Words.Chat.DeleteEverywhere, Words.Common.Delete))
        {
            return;
        }
        try
        {
            await Task.Run(() => xenon.Call<JsonElement>("delete", new { chat = deleted.Id }));
        }
        catch (InvalidOperationException failure)
        {
            open()?.Tell(Words.Chat.DeleteFailed(failure.Message));
        }
    }
}
