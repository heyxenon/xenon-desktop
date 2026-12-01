using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Xenon;

sealed partial class ChatView : UserControl
{
    // How long a chat may take to open before the window says it's loading.
    static readonly TimeSpan slowToOpen = TimeSpan.FromMilliseconds(300);

    readonly Bind xenon;
    readonly Node node;
    readonly Dictionary<string, Turn> turns = []; // each chat's last turn

    readonly List<Entry> entries = []; // oldest first
    readonly ObservableCollection<Line> lines = [];
    Queued[] queued = [];
    readonly List<Waiting> sending = []; // until the queue or send's answer has them
    bool loading;
    (string Headline, string Why)? trouble; // why a call failed, until the next one
    string? continueIn; // the chat whose turn lacked access, until Continue is sent

    // When the open chat's turn started and its first line, so the current tool
    // isn't taken from an earlier turn.
    DateTime? runningSince;
    int turnStart;
    bool wasRunning;
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };

    // opened counts the chats opened, so an answer that comes after the
    // person moved on is dropped. queueNews and wholeNews count the queue
    // events and whole histories, so a slower read doesn't undo them.
    int opened, queueNews, wholeNews;

    public ChatView(Bind xenon, Node node)
    {
        InitializeComponent();
        this.xenon = xenon;
        this.node = node;
        history.ItemsSource = lines;
        // Tunnel, so Enter sends before the box adds a new line.
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        input.TextChanged += (_, _) => Show();
        clock.Tick += (_, _) => ShowWorking();
        Show();
    }

    // Null for a new chat that has no ID yet.
    public string? Id { get; private set; }

    public event Action? ChatStarted;
    public event Action? ChooseModel;

    // Counts a turn running on any device.
    public bool IsAnswering(string chat) => turns.GetValueOrDefault(chat)?.Running == true;

    bool Running => Id != null && turns.GetValueOrDefault(Id)?.Running == true;

    // Catches up on turns that began before this view existed.
    public void KeepTurns(IEnumerable<Chat> chats)
    {
        foreach (var chat in chats)
        {
            if (chat.Turn is { } turn)
            {
                turns[chat.Id] = turn;
            }
        }
        Show();
    }

    // A null id opens a new chat.
    public void Open(string? id)
    {
        if (id != null && id == Id)
        {
            return;
        }
        opened++;
        Id = id;
        node.Voice.InChat(id);
        entries.Clear();
        lines.Clear();
        sending.Clear();
        ShowQueue([]);
        DropSteps();
        loading = false;
        trouble = null;
        runningSince = null;
        wasRunning = false;
        clock.Stop();
        Show();
        if (id != null)
        {
            _ = Load(id);
        }
    }

    public void FocusBox() => input.Focus();

    // Shows why an action the window took for this chat failed.
    public void Tell(string why)
    {
        trouble = (why, "");
        Show();
    }

    // Entries that arrive during the read are kept after the ones read.
    async Task Load(string id)
    {
        var at = opened;
        var (queueSeen, wholeSeen) = (queueNews, wholeNews);
        var reading = Task.Run(() => (xenon.Call<Entry[]>("history", new { chat = id }), xenon.Call<Queued[]>("queue", new { chat = id })));
        if (await Task.WhenAny(reading, Task.Delay(slowToOpen)) != reading && at == opened)
        {
            loading = true;
            Show();
        }
        try
        {
            var (read, queue) = await reading;
            if (at != opened)
            {
                return;
            }
            if (wholeNews == wholeSeen)
            {
                var arrived = entries.ToList();
                entries.Clear();
                lines.Clear();
                Add(read);
                Add(arrived);
            }
            if (queueNews == queueSeen)
            {
                ShowQueue(queue);
            }
        }
        catch (InvalidOperationException e)
        {
            if (at == opened)
            {
                trouble = (Words.Chat.OpenFailed, e.Message);
            }
        }
        if (at == opened)
        {
            loading = false;
            Show();
            ScrollToEnd();
        }
    }

    // Other chats' events only update their turns.
    public void OnEvent(string topic, JsonElement body)
    {
        var chat = body.GetProperty("chat").GetString()!;
        if (topic == "turn")
        {
            var turn = body.Deserialize<Turn>(GoJson.Options)!;
            turns[chat] = turn;
            NoteLackedAccess(turn);
        }
        if (chat != Id)
        {
            return;
        }
        var atEnd = AtEnd();
        switch (topic)
        {
            case "turn":
                if (!Running)
                {
                    DropSteps();
                }
                break;
            case "history":
                OnHistory(body.Deserialize<HistoryNews>(GoJson.Options)!);
                break;
            case "step":
                AddStep(body.Deserialize<StepNews>(GoJson.Options)!.Parts);
                break;
            case "queue":
                queueNews++;
                ShowQueue(body.Deserialize<QueueNews>(GoJson.Options)!.Queue);
                break;
        }
        Show();
        if (atEnd)
        {
            ScrollToEnd();
        }
    }

    // A device runs one turn at a time, so a tool that lacked access ran in the
    // turn that just ended here.
    void NoteLackedAccess(Turn turn)
    {
        if (!turn.Running && Here(turn.Device) && Tools.TakeLackedAccess())
        {
            continueIn = turn.Chat;
        }
    }

    // A whole history replaces the lines, as after a fork; a stored reply
    // replaces its streamed steps.
    void OnHistory(HistoryNews news)
    {
        if (news.Whole)
        {
            wholeNews++;
            entries.Clear();
            lines.Clear();
        }
        Add(news.Entries);
        if (news.Entries.Any(entry => entry.Author == "xenon"))
        {
            DropSteps();
        }
    }

    void Add(IEnumerable<Entry> more)
    {
        foreach (var entry in more)
        {
            if (entries.Exists(shown => shown.Id == entry.Id))
            {
                continue;
            }
            entries.Add(entry);
            foreach (var line in Lines.Of(entry))
            {
                Lines.Add(lines, line);
            }
        }
    }

    void AddStep(Part[] parts)
    {
        foreach (var part in parts)
        {
            if (part.Thought)
            {
                thinking.Text += part.Text;
                thinkingFold.IsVisible = true;
            }
            else
            {
                replying.Text += part.Text;
                replying.IsVisible = true;
            }
        }
    }

    void DropSteps()
    {
        thinking.Text = replying.Text = "";
        thinkingFold.IsVisible = replying.IsVisible = false;
    }

    void ShowQueue(Queued[] queue)
    {
        queued = queue;
        sending.RemoveAll(message => queue.Any(waits => waits.Id == message.Id));
        ShowWaiting();
    }

    void ShowWaiting()
    {
        waiting.ItemsSource = queued
            .Select(message => new Waiting(message.Id, message.Text, Caption(message), CanTakeBack: true))
            .Concat(sending)
            .ToArray();
    }

    string Caption(Queued message) => Here(message.From) ? Words.Chat.Waiting : Words.Chat.WaitingFrom(message.From);

    // Minutes and seconds, as a clock shows them.
    public static string Clock(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";

    // A device that hasn't joined yet has the name "".
    bool Here(string device) => device == "" || device == node.Name;

    void Show()
    {
        var turn = Id == null ? null : turns.GetValueOrDefault(Id);
        var running = Running;
        loadingBar.IsVisible = loading;
        FollowTurn(running);
        working.IsVisible = running;
        ShowWorking();
        note.Text = turn?.State switch
        {
            // A reply stopped part way already says so under its text.
            "stopped" when entries.LastOrDefault()?.Stopped == true => null,
            "stopped" => Words.Chat.Stopped,
            "away" => Words.Chat.Away(turn.Device),
            _ => null,
        };
        note.IsVisible = note.Text != null;
        var shownTrouble = trouble ?? (turn?.State == "failed" ? (Words.Chat.CouldntFinish, GoJson.Say(turn.Error ?? "")) : null);
        ShowTrouble(shownTrouble);
        continueButton.IsVisible = Id != null && Id == continueIn && !running;
        empty.IsVisible = lines.Count == 0 && queued.Length + sending.Count == 0 && !running && !loading && shownTrouble == null;
        ShowButtons(running);
        ShowAnswers();
    }

    void FollowTurn(bool running)
    {
        if (running && runningSince == null)
        {
            runningSince = DateTime.Now;
            turnStart = lines.Count;
            clock.Start();
        }
        else if (!running && runningSince != null)
        {
            runningSince = null;
            clock.Stop();
        }
        if (wasRunning && !running && lines.LastOrDefault() is Wrote reply)
        {
            announcer.Text = reply.Spoken;
        }
        wasRunning = running;
    }

    void ShowWorking()
    {
        var turn = Id == null ? null : turns.GetValueOrDefault(Id);
        var doing = turn == null || Here(turn.Device) ? CurrentTool() ?? Words.Chat.Working : Words.Chat.WorkingOn(turn.Device);
        workingText.Text = runningSince is { } since ? Words.Chat.WorkingFor(doing, Clock(DateTime.Now - since)) : doing;
    }

    string? CurrentTool()
    {
        for (var i = lines.Count - 1; i >= turnStart; i--)
        {
            if (lines[i] is Said)
            {
                return null;
            }
            if (lines[i] is Work work && work.Steps.OfType<Ran>().LastOrDefault() is { } ran)
            {
                return ran.Name;
            }
        }
        return null;
    }

    void ShowTrouble((string Headline, string Why)? shown)
    {
        troubleView.IsVisible = shown != null;
        troubleHeadline.Text = shown?.Headline;
        troubleWhy.Text = shown?.Why;
        troubleWhy.IsVisible = !string.IsNullOrEmpty(shown?.Why);
    }

    // With no model, nothing can answer, so the chat says so and offers the
    // model page in place of sending.
    void ShowAnswers()
    {
        var answers = node.HasModel;
        var status = node.Status;
        var run = node.Local?.State switch
        {
            "stopped" or "failed" => Words.Common.Start,
            "starting" => Words.Common.Stop,
            _ => null,
        };
        emptyText.Text = status ?? (answers ? Words.Chat.Empty : Words.Model.NothingAnswers);
        chooseModel.IsVisible = (status != null || !answers) && node.Local == null;
        runModel.Content = runModelLine.Content = run;
        runModel.IsVisible = run != null;
        input.PlaceholderText = answers ? Words.Chat.Ask : Words.Model.ChooseWho;
        statusLine.Text = status;
        statusLine.IsVisible = status != null && !empty.IsVisible;
        runModelLine.IsVisible = run != null && !empty.IsVisible;
        var voice = node.Voice;
        heardLine.Text = voice.Line ?? (voice.Heard.Length > 0 ? voice.Heard : voice.Talking ? Words.Voice.Listening : null);
        heardLine.IsVisible = heardLine.Text != null;
        var talk = voice.Talking ? Words.Voice.StopTalking : Words.Voice.Talk;
        AutomationProperties.SetName(mic, talk);
        ToolTip.SetTip(mic, talk);
    }

    void OnChooseModel(object? sender, RoutedEventArgs e) => ChooseModel?.Invoke();

    void OnMic(object? sender, RoutedEventArgs e) => node.Voice.Talk(!node.Voice.Talking);

    async void OnRunModel(object? sender, RoutedEventArgs e)
    {
        try
        {
            await node.RunModel(node.Local?.State is "stopped" or "failed");
        }
        catch (InvalidOperationException)
        {
            // The status line keeps saying how the model is.
        }
    }

    // ShowModel brings the chat up to date after who answers changed.
    public void ShowModel() => Show();

    // A button that hides hands the focus to the box, so it isn't lost.
    void ShowButtons(bool running)
    {
        var focusWasOnButton = stop.IsFocused || send.IsFocused || mic.IsFocused;
        var blank = string.IsNullOrWhiteSpace(input.Text);
        stop.IsVisible = running;
        mic.IsVisible = blank && node.HasModel;
        send.IsVisible = (!running || !blank) && !mic.IsVisible;
        send.IsEnabled = !StartingChat && node.HasModel;
        if (focusWasOnButton && !(stop.IsFocused || send.IsFocused || mic.IsFocused))
        {
            input.Focus();
        }
    }

    // New lines keep the chat at the end only if it was there, so reading above
    // isn't interrupted.
    bool AtEnd() => scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 8;

    void ScrollToEnd() => Dispatcher.UIThread.Post(scroll.ScrollToEnd, DispatcherPriority.Background);
}
