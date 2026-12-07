using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Xenon;

// Closing the window hides it; xenon keeps running in the tray.
sealed partial class MainWindow : Window
{
    readonly Node node;
    readonly Screens screens;
    readonly Update update;
    ChatView? chat;
    readonly ChatList chatList;
    readonly Joining joining = new();

    public MainWindow(Node node, Screens screens, Update update)
    {
        this.screens = screens;
        this.update = update;
        InitializeComponent();
        Icon = new WindowIcon(typeof(MainWindow).Assembly.GetManifestResourceStream("app-icon-256.png")!);
        this.node = node;
        chatList = new ChatList(node, () => chat);
        chatList.Picked += () => body.Content = chat;
        chatList.OpenDeleted += () => NewChat();
        chatsPane.Content = chatList;
        joining.Done += OnJoined;
        joining.General += () => intro.Content = new GeneralPage(update, ShowJoining);
        node.Started += OnStarted;
        node.Changed += OnChanged;
        node.Chatted += OnChatted;
        node.Voice.TalksIn += FollowTalk;
        screens.Changed += ShowScreenProblem;
        // Only while xenon is starting; a window opened later shows at once.
        if (node.Xenon == null)
        {
            Opened += (_, _) => splash.Play();
        }
        OnStarted();
        OnChanged();
        ShowShortcutProblem();
        ShowScreenProblem();
        version.Text = Words.App.Version(typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "");
    }

    void OnChanged()
    {
        var signIn = node.Link != null || node.Error != null;
        if (intro.Content == null && (!Node.Welcomed || signIn))
        {
            intro.Content = joining;
        }
        if (intro.Content == joining)
        {
            joining.Update(node);
        }
        ShowIntro();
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

    // The sign-in may have moved on while General was open.
    void ShowJoining()
    {
        intro.Content = joining;
        joining.Update(node);
    }

    // On the network: the first run goes on to who answers, then the
    // permissions, and signing in again is done.
    void OnJoined()
    {
        intro.Content = Node.Welcomed ? null : new ModelPage(node, ShowPermissions);
        ShowIntro();
    }

    void ShowPermissions() => intro.Content = new PermissionsPage(node, screens, FinishFirstRun);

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

    // FollowTalk shows the chat talk is on in, as a new one Go named.
    void FollowTalk(string id) => chat?.Open(id);

    void FinishFirstRun()
    {
        Node.SetWelcomed();
        FirstRunFinished?.Invoke();
        intro.Content = null;
        ShowIntro();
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
        node.Voice.TalksIn -= FollowTalk;
        screens.Changed -= ShowScreenProblem;
        base.OnClosed(e);
    }

    public void ShowShortcutProblem()
    {
        shortcutProblem.Text = GlobalShortcut.Problem;
        shortcutProblem.IsVisible = GlobalShortcut.Problem != null;
    }

    void ShowScreenProblem()
    {
        screenProblem.Text = screens.Problem;
        screenProblem.IsVisible = screens.Problem != null;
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
        chat.ChatStarted += chatList.Repick;
        chat.ChooseModel += ShowModelPage;
        _ = chatList.Load(xenon);
        chat.Open(open);
        ShowChat();
        Dispatcher.UIThread.Post(() => splash.Land(intro.Content == joining ? joining.Mark : sideMark), DispatcherPriority.Loaded);
    }

    public void FocusInput() => chat?.FocusBox();

    void ShowChat()
    {
        body.Content = chat;
        chatList.Repick();
        Dispatcher.UIThread.Post(() => chat?.FocusBox(), DispatcherPriority.Loaded);
    }

    void OnChatted(string topic, JsonElement body)
    {
        if (topic == "chats")
        {
            chatList.List(body.Deserialize<Chat[]>(GoJson.Options)!);
            return;
        }
        chat?.OnEvent(topic, body);
        if (topic == "turn")
        {
            chatList.Refresh();
        }
    }

    void ShowPage(Control page)
    {
        body.Content = page;
        chatList.Repick();
    }

    void OnDevices(object? sender, RoutedEventArgs e) => ShowPage(new DevicesPage(node, screens));

    void OnPermissions(object? sender, RoutedEventArgs e) => ShowPage(new PermissionsPage(node, screens));

    void OnPlugins(object? sender, RoutedEventArgs e) => ShowPage(new PluginsPage(node, NewChat, title => chatList.IdOf(title), OpenChat));

    void OnGeneral(object? sender, RoutedEventArgs e) => ShowPage(new GeneralPage(update));

    void OnNewChat(object? sender, RoutedEventArgs e) => NewChat();

    public void NewChat(string? draft = null)
    {
        chat?.Open(null);
        ShowChat();
        if (draft != null)
        {
            chat?.Draft(draft);
        }
    }

    void OnChangeModel(object? sender, RoutedEventArgs e) => ShowModelPage();

    public void ShowModelPage()
    {
        if (node.Xenon != null)
        {
            ShowPage(new ModelPage(node));
        }
    }
}
