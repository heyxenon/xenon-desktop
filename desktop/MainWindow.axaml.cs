using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Xenon;

// Closing the window hides it; xenon keeps running in the tray.
sealed partial class MainWindow : Window
{
    readonly Node node;
    ChatView? chat;
    bool listing; // set while the list is filled, so its selection isn't a pick
    Chat[] chats = [];
    readonly Onboarding onboarding = new();
    string? renaming; // the chat whose title is being edited

    public MainWindow(Node node)
    {
        InitializeComponent();
        Icon = new WindowIcon(typeof(MainWindow).Assembly.GetManifestResourceStream("app-icon-256.png")!);
        this.node = node;
        onboarding.Done += OnOnboarded;
        node.Started += OnStarted;
        node.Changed += OnChanged;
        node.Chatted += OnChatted;
        // Only while xenon is starting; a window opened later shows at once.
        if (node.Xenon == null)
        {
            Opened += (_, _) => splash.Play();
        }
        OnStarted();
        OnChanged();
        ShowShortcutProblem();
        version.Text = Words.App.Version(typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "");
        Activated += (_, _) => ShowSummaries();
    }

    // The foot's one-line summaries: the devices online, who answers, and
    // what isn't allowed yet.
    async void ShowSummaries()
    {
        devicesSummary.Text = Words.Devices.OnlineCount(node.Peers.Count(peer => peer.Online) + (node.Name != null ? 1 : 0));
        modelSummary.Text = ModelPicker.SavedName() ?? Words.Model.ChooseWho;
        var off = await PermissionsPage.OffCount();
        permissionsSummary.Text = off > 0 ? Words.Permissions.OffCount(off) : Words.Permissions.AllAllowed;
    }

    void OnChanged()
    {
        var signIn = node.Link != null || node.Error != null;
        if (intro.Content == null && (!Node.Welcomed || signIn))
        {
            intro.Content = onboarding;
        }
        if (intro.Content == onboarding)
        {
            onboarding.Update(node, Node.Welcomed);
        }
        ShowIntro();
        ShowSummaries();
        chat?.ShowModel();
        (body.Content as DevicesPage)?.Update();
    }

    void ShowIntro()
    {
        var hidden = !joined.IsVisible;
        intro.IsVisible = intro.Content != null;
        joined.IsVisible = !intro.IsVisible;
        if (hidden && joined.IsVisible)
        {
            // Hidden controls can't take the focus, so it goes in once shown.
            Dispatcher.UIThread.Post(FocusInput, DispatcherPriority.Loaded);
        }
    }

    // On the network with who answers decided: the first run goes on to the
    // permissions, and signing in again is done.
    void OnOnboarded()
    {
        intro.Content = Node.Welcomed ? null : new PermissionsPage(FinishFirstRun);
        ShowIntro();
    }

    // The model chosen in the first run takes effect now, since restarting
    // xenon earlier would have lost a sign-in under way.
    // FirstRunFinished is raised when the person reaches the chat for the first time.
    public event Action? FirstRunFinished;

    // The open chat, which the quick-ask panel sends to.
    public string? OpenChatId => chat?.Id;

    // Answering says whether the open chat's turn runs now.
    public bool Answering => chat?.Id is { } id && chat.IsAnswering(id);

    // OpenChat shows a chat the panel followed, or a new one for null.
    public void OpenChat(string? id)
    {
        chat?.Open(id);
        ShowChat();
    }

    void FinishFirstRun()
    {
        Node.SetWelcomed();
        FirstRunFinished?.Invoke();
        intro.Content = null;
        ShowIntro();
        ShowSummaries();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    // A window destroyed from outside xenon lets go of the node.
    protected override void OnClosed(EventArgs e)
    {
        node.Started -= OnStarted;
        node.Changed -= OnChanged;
        node.Chatted -= OnChatted;
        base.OnClosed(e);
    }

    public void ShowShortcutProblem()
    {
        shortcutProblem.Text = GlobalShortcut.Problem;
        shortcutProblem.IsVisible = GlobalShortcut.Problem != null;
    }

    // Keeps the open chat across a new Bind, as after the model changes.
    void OnStarted()
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        var open = chat?.Id;
        chat = new ChatView(xenon, node);
        chat.ChatStarted += PickOpenChat;
        chat.ChooseModel += ShowModelPicker;
        _ = ListChats(xenon);
        chat.Open(open);
        PickOpenChat();
        ShowChat();
        Dispatcher.UIThread.Post(() => splash.Land(intro.Content == onboarding ? onboarding.Mark : sideMark), DispatcherPriority.Loaded);
    }

    // Focuses the model picker's first box, or else the chat's message box.
    public void FocusInput()
    {
        if (body.Content is ModelPicker picker)
        {
            picker.FocusFirst();
        }
        else
        {
            chat?.FocusBox();
        }
    }

    void ShowChat()
    {
        body.Content = chat;
        PickOpenChat();
        Dispatcher.UIThread.Post(() => chat?.FocusBox(), DispatcherPriority.Loaded);
    }

    async Task ListChats(Bind xenon)
    {
        try
        {
            List(await Task.Run(() => xenon.Call<Chat[]>("chats", new { })));
        }
        catch (InvalidOperationException)
        {
            noChats.Text = Words.Chat.CouldntList;
            noChats.IsVisible = true;
        }
    }

    void OnChatted(string topic, JsonElement body)
    {
        if (topic == "chats")
        {
            List(body.Deserialize<Chat[]>(GoJson.Options)!);
            return;
        }
        chat?.OnEvent(topic, body);
        if (topic == "turn")
        {
            ShowChats();
        }
    }

    void List(Chat[] listed)
    {
        chats = listed;
        chat?.KeepTurns(chats);
        noChats.Text = Words.Chat.None;
        noChats.IsVisible = chats.Length == 0;
        ShowChats();
    }

    // Rebuilding the rows would drop a title being typed, so they wait for it.
    void ShowChats()
    {
        if (renaming == null)
        {
            FillChats();
        }
    }

    void FillChats()
    {
        chatList.ItemsSource = chats.Select(listed => new ChatRow(listed, chat?.IsAnswering(listed.Id) == true, listed.Id == renaming)).ToArray();
        PickOpenChat();
    }

    // A new chat appears in the list once its first message is stored, which
    // can be before or after send returns.
    void PickOpenChat()
    {
        listing = true;
        chatList.SelectedItem = (chatList.ItemsSource as ChatRow[])?.FirstOrDefault(row => row.Chat.Id == chat?.Id);
        listing = false;
    }

    void OnPicked(object? sender, SelectionChangedEventArgs e)
    {
        if (!listing && chatList.SelectedItem is ChatRow picked && chat != null)
        {
            chat.Open(picked.Chat.Id);
            body.Content = chat;
        }
    }

    void OnDeleteChat(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ChatRow row)
        {
            Delete(row.Chat);
        }
    }

    void OnChatListKey(object? sender, KeyEventArgs e)
    {
        if (renaming != null || chatList.SelectedItem is not ChatRow row)
        {
            return;
        }
        if (e.Key == Avalonia.Input.Key.Delete)
        {
            e.Handled = true;
            Delete(row.Chat);
        }
        else if (e.Key == Avalonia.Input.Key.F2)
        {
            e.Handled = true;
            StartRename(row.Chat);
        }
    }

    void OnRenameChat(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ChatRow row)
        {
            StartRename(row.Chat);
        }
    }

    void StartRename(Chat renamed)
    {
        renaming = renamed.Id;
        FillChats();
        Dispatcher.UIThread.Post(FocusTitleBox, DispatcherPriority.Loaded);
    }

    void FocusTitleBox()
    {
        var row = (chatList.ItemsSource as ChatRow[])?.FirstOrDefault(row => row.Renaming);
        if (row != null && chatList.ContainerFromItem(row)?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } box)
        {
            box.Focus();
            box.SelectAll();
        }
    }

    // Shows any titles that changed while one was being edited.
    void EndRename()
    {
        renaming = null;
        FillChats();
    }

    // Only after a rename by keyboard; a click elsewhere keeps its focus.
    void FocusList() => (chatList.ContainerFromIndex(Math.Max(chatList.SelectedIndex, 0)) ?? (Control)chatList).Focus();

    async void OnRenameKey(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: ChatRow row } box)
        {
            return;
        }
        switch (e.Key)
        {
            case Avalonia.Input.Key.Enter:
                e.Handled = true;
                var title = box.Text?.Trim() ?? "";
                EndRename();
                FocusList();
                if (title.Length > 0 && title != row.Name)
                {
                    await Rename(row.Chat, title);
                }
                break;
            case Avalonia.Input.Key.Escape:
                e.Handled = true;
                EndRename();
                FocusList();
                break;
            case Avalonia.Input.Key.Up or Avalonia.Input.Key.Down:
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
            chat?.Tell(Words.Chat.RenameFailed(failure.Message));
        }
    }

    async void Delete(Chat deleted)
    {
        if (node.Xenon is not { } xenon || !await Confirm.Ask(this, Words.Chat.DeleteAsk, Words.Chat.DeleteEverywhere, Words.Common.Delete))
        {
            return;
        }
        try
        {
            await Task.Run(() => xenon.Call<JsonElement>("delete", new { chat = deleted.Id }));
            if (chat?.Id == deleted.Id)
            {
                NewChat();
            }
        }
        catch (InvalidOperationException failure)
        {
            chat?.Tell(Words.Chat.DeleteFailed(failure.Message));
        }
    }

    // Unpicks the chat, so picking even the open one goes back to it.
    void ShowPage(Control page)
    {
        listing = true;
        chatList.SelectedItem = null;
        listing = false;
        body.Content = page;
    }

    void OnDevices(object? sender, RoutedEventArgs e) => ShowPage(new DevicesPage(node));

    void OnPermissions(object? sender, RoutedEventArgs e) => ShowPage(new PermissionsPage());

    void OnNewChat(object? sender, RoutedEventArgs e) => NewChat();

    public void NewChat()
    {
        chatList.SelectedItem = null;
        chat?.Open(null);
        ShowChat();
    }

    void OnChangeModel(object? sender, RoutedEventArgs e) => ShowModelPicker();

    // The foot's summary reads the saved choice, which is kept after Go takes it.
    void OnModelSaved(string name)
    {
        ShowSummaries();
        ShowChat();
    }

    public void ShowModelPicker()
    {
        if (node.Xenon != null)
        {
            ShowPage(new ModelPicker(node, OnModelSaved, ShowChat));
        }
    }
}
