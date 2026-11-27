using System.Text.Json;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
#if WINDOWS
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
#endif

namespace Xenon;

sealed partial class AskPanel : Window
{
    readonly Node node;
    readonly Func<string?> currentChat; // the chat the panel sends to, as the main window has it open
    readonly Action<string?> openInChat;
    readonly Action chooseModel;
    readonly Dictionary<string, PixelPoint> places = []; // where the person left the panel, per screen
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };

    string? following; // the chat whose turn the panel shows
    DateTime? since; // when that turn started, while it runs
    bool kept; // an answer shows until the panel is closed
    string written = ""; // the reply as it streams
    int toolCalls;
    CancellationTokenSource? breathing;
    bool placing; // the panel is being shown and placed

    public AskPanel(Node node, Func<string?> currentChat, Action<string?> openInChat, Action chooseModel)
    {
        InitializeComponent();
        this.node = node;
        this.currentChat = currentChat;
        this.openInChat = openInChat;
        this.chooseModel = chooseModel;
        node.Chatted += OnChatted;
        node.Changed += () => chooseWhere.IsVisible = node.Status != null || !node.HasModel;
        // Tunnel, so Enter sends and Esc steps back before the box sees them.
        box.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        clock.Tick += (_, _) => ShowMeta();
        // Clicking elsewhere puts it away, unless it has something to show.
        Deactivated += (_, _) =>
        {
            if (since == null && !kept)
            {
                PutAway();
            }
        };
        PositionChanged += (_, _) => Remember();
    }

    // Open shows the panel at its place, ready to type; hint replaces the
    // box's usual placeholder this once.
    public void Open(string? hint = null)
    {
        chooseWhere.IsVisible = node.Status != null || !node.HasModel;
        box.PlaceholderText = hint ?? Words.Chat.Ask;
        Appear();
        Activate();
        Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Loaded);
    }

    // ShowRunning shows the panel, without taking the focus, for a turn that
    // runs while the main window is in the back.
    public void ShowRunning(string chat)
    {
        following = chat;
        ShowActivated = false;
        Appear();
        ShowActivated = true;
    }

    // PutAway hides the panel and drops a kept answer.
    public void PutAway()
    {
        kept = false;
        answer.IsVisible = false;
        Hide();
    }

    // Appear shows the panel where it belongs when it wasn't showing.
    void Appear()
    {
        placing = true;
        if (!IsVisible)
        {
            Place();
        }
        Show();
        placing = false;
        // Without a compositor the corners outside the rounding show black.
        if (ActualTransparencyLevel == WindowTransparencyLevel.None)
        {
            frame.CornerRadius = default;
        }
        HideFromCapture();
    }

    // Centred near the top of the main screen, unless the person moved it
    // there. Avalonia can't tell which screen the pointer is on.
    void Place()
    {
        if ((Screens.Primary ?? Screens.All.FirstOrDefault()) is not { } screen)
        {
            return;
        }
        var area = screen.WorkingArea;
        var fromTop = (double)this.FindResource("SpacePanelFromTop")!;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = places.TryGetValue(area.ToString(), out var at)
            ? at
            : new PixelPoint(area.X + (area.Width - (int)(Width * screen.Scaling)) / 2, area.Y + (int)(fromTop * screen.Scaling));
    }

    // Only where the person moved it, not where the window manager first put it.
    void Remember()
    {
        if (!placing && IsVisible && Screens.ScreenFromWindow(this) is { } screen)
        {
            places[screen.WorkingArea.ToString()] = Position;
        }
    }

    // Dragging anywhere but the box and buttons moves the panel.
    void OnDrag(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not (TextBox or Button) && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Send();
        }
        else if (e.Key == Avalonia.Input.Key.Escape)
        {
            e.Handled = true;
            if (since != null)
            {
                Stop();
            }
            else
            {
                PutAway();
            }
        }
    }

    async void Send()
    {
        var text = box.Text?.Trim();
        if (string.IsNullOrEmpty(text) || node.Xenon is not { } xenon || !node.HasModel)
        {
            return;
        }
        box.Text = "";
        box.PlaceholderText = Words.Chat.Ask;
        toolCalls = 0;
        kept = false;
        answer.IsVisible = false;
        var chat = currentChat() ?? following;
        try
        {
            following = (await Task.Run(() => xenon.Call<Sent>("send", new { chat, text, message = Guid.NewGuid().ToString() }))).Chat;
        }
        catch (InvalidOperationException failure)
        {
            box.Text = text;
            Answer(Words.Chat.SendFailed(failure.Message));
        }
    }

    async void Stop()
    {
        if (following is not { } chat || node.Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            await Task.Run(() => xenon.Call<JsonElement>("stop", new { chat }));
        }
        catch (InvalidOperationException failure)
        {
            Answer(Words.Chat.StopFailed(failure.Message));
        }
    }

    void OnChatted(string topic, JsonElement body)
    {
        if (topic is not ("turn" or "step" or "history") || body.GetProperty("chat").GetString() != following)
        {
            return;
        }
        switch (topic)
        {
            case "turn":
                FollowTurn(body.Deserialize<Turn>(GoJson.Options)!);
                break;
            case "step":
                written += string.Concat(body.Deserialize<StepNews>(GoJson.Options)!.Parts.Where(part => !part.Thought).Select(part => part.Text));
                break;
            case "history" when since != null:
                Count(body.Deserialize<HistoryNews>(GoJson.Options)!.Entries);
                break;
        }
    }

    // A stored reply replaces what streamed; each tool call is a step.
    void Count(Entry[] entries)
    {
        foreach (var entry in entries.Where(entry => entry.Author == "xenon"))
        {
            toolCalls += entry.Parts.Count(part => part.FunctionCall != null);
            var text = string.Concat(entry.Parts.Where(part => part.FunctionCall == null && !part.Thought).Select(part => part.Text));
            if (text.Length > 0)
            {
                written = text;
            }
        }
    }

    void FollowTurn(Turn turn)
    {
        if (turn.Running)
        {
            since = DateTime.Now;
            written = "";
            toolCalls = 0;
            answer.IsVisible = false;
            Breathe(true);
            clock.Start();
        }
        else if (since is { } started)
        {
            since = null;
            Breathe(false);
            clock.Stop();
            Answer(turn.State == "failed" ? Words.Chat.Failed(GoJson.Say(turn.Error ?? "")) : written);
            meta.Text = ChatView.Clock(DateTime.Now - started);
        }
        stop.IsVisible = since != null;
        close.IsVisible = since == null;
        ShowMeta();
    }

    // An answer stays only when the panel was open to see it end.
    void Answer(string text)
    {
        reply.Text = text;
        steps.Content = Words.Panel.Steps(toolCalls);
        steps.IsVisible = toolCalls > 0;
        answer.IsVisible = IsVisible;
        kept = IsVisible;
    }

    void ShowMeta()
    {
        if (since is { } started)
        {
            meta.Text = Words.Panel.EscToStop(ChatView.Clock(DateTime.Now - started));
        }
    }

    // The orb breathes in the work colour while a turn runs.
    void Breathe(bool working)
    {
        breathing?.Cancel();
        mark.Opacity = working ? 1 : 0.5;
        glow.Opacity = 0;
        if (!working)
        {
            return;
        }
        if (Motion.Reduced)
        {
            glow.Opacity = 0.5;
            return;
        }
        breathing = new CancellationTokenSource();
        _ = new Animation
        {
            Duration = (TimeSpan)this.FindResource("MotionBreathe")!,
            IterationCount = IterationCount.Infinite,
            PlaybackDirection = PlaybackDirection.Alternate,
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0.15) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 0.8) } },
            },
        }.RunAsync(glow, breathing.Token);
    }

    void OnStop(object? sender, RoutedEventArgs e) => Stop();

    void OnClose(object? sender, RoutedEventArgs e) => PutAway();

    void OnOpenInChat(object? sender, RoutedEventArgs e) => openInChat(following);

    void OnChooseModel(object? sender, RoutedEventArgs e) => chooseModel();

    // The window manager's close only puts it away, so the shortcut finds it again.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            PutAway();
        }
        base.OnClosing(e);
    }

#if WINDOWS
    // Kept out of screen capture, so xenon's own screen tools never see it.
    void HideFromCapture()
    {
        if (TryGetPlatformHandle() is { } handle)
        {
            PInvoke.SetWindowDisplayAffinity(new HWND(handle.Handle), WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE);
        }
    }
#else
    // Linux has no way for a window to keep out of screen capture.
    static void HideFromCapture()
    {
    }
#endif
}
