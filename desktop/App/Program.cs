using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Xenon;

// One app for Windows and Linux; it keeps running in the tray after its window
// closes, until Quit.
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
#if WINDOWS
        // Velopack runs xenon during install and update to set it up, and quits it after.
        Velopack.VelopackApp.Build().Run();
#endif
        if (Instance.Knock(args) is { } answer)
        {
            if (answer.Length > 0)
            {
                Console.Error.WriteLine(answer);
                Environment.Exit(1);
            }
            return;
        }
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }
}

sealed partial class App : Application
{
    readonly Node node = new();
    readonly Update update;
    MainWindow? window;
    Screens? screens;
    AskPanel? panel;

    public App() => update = new Update(node);

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            node.Start();
            desktop.Exit += (_, _) => node.Stop();
            screens = new Screens(node);
            screens.Opened += screen => new WatchWindow(screen, node).Show();
            // "Hey xenon" opens the quick-ask panel on the chat it talks in.
            node.Voice.Woke += chat => Panel().ShowRunning(chat);
            // Wake or talk that waits for the person's voice opens teaching.
            node.Voice.TeachAsked += () => TeachWindow.Open(node, window);
            // The tray icon and the node's events keep the Tray alive.
            new Tray(node, screens, Open, () => Ask(), NewChat, () => desktop.Shutdown());
            _ = Instance.Listen(Take);
            _ = StartGlobalShortcut();
            TakeOwn(desktop.Args ?? []);
        }
        base.OnFrameworkInitializationCompleted();
    }

    // Take acts on a command line, this start's or another's: a signal goes
    // to Go, and anything else opens the window, unless it starts xenon in
    // the background. It answers why a signal failed.
    async Task<string?> Take(string[] args)
    {
        if (Signal.Of(args) is { } signal)
        {
            return await Signal.Send(node, signal);
        }
#if DEBUG
        // For tests: `Xenon.Desktop talk on|off`, as the mic button, and
        // `Xenon.Desktop hear <file>`, a 16 kHz WAV, by its full path, heard
        // as if from the mic.
        switch (args)
        {
            case ["talk", var on]:
                Dispatcher.UIThread.Post(() => node.Voice.Talk(on == "on"));
                return null;
            case ["hear", var path] when node.Xenon is { } xenon:
                return await xenon.CallAsync("hear_file", new { path });
        }
#endif
        if (!args.Contains(Startup.Background))
        {
            Open();
        }
        return null;
    }

    async void TakeOwn(string[] args)
    {
        if (await Take(args) is { } failed)
        {
            Console.Error.WriteLine(failed);
        }
    }

    // Open brings xenon's window up, ready to type a message.
    void Open() => Front().FocusInput();

    // Front brings xenon's window to the front, from the tray if it's there.
    public MainWindow Front()
    {
        if (window == null)
        {
            window = new MainWindow(node, screens!, update);
            // Closing it only hides it, but a window closed from outside
            // xenon can't be shown again, so the next open makes a new one.
            window.Closed += (_, _) => window = null;
            // The panel gives way to the window, and stands in for it while a
            // turn runs with the window in the back.
            window.Activated += (_, _) => panel?.PutAway();
            window.Deactivated += (_, _) => ShowRunning();
            // After the window has put the focus in its chat, so the panel keeps it.
            window.FirstRunFinished += () => Dispatcher.UIThread.Post(() => Ask(Words.Start.ShortcutHint("Alt+Shift+Space")), DispatcherPriority.Background);
        }
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }
        window.Show();
        window.Activate();
        return window;
    }

    // StartGlobalShortcut opens xenon each time the person presses the xenon
    // shortcut, from any app. Once xenon knows whether the keys reach it, the
    // window says why they don't, if they don't.
    async Task StartGlobalShortcut()
    {
        await GlobalShortcut.Start(() => Dispatcher.UIThread.Post(() => Ask()));
        window?.ShowShortcutProblem();
    }

    // Ask opens the quick-ask panel, the xenon shortcut's answer.
    void Ask(string? hint = null) => Panel().Open(hint);

    void ShowRunning()
    {
        if (window is { Answering: true, OpenChatId: { } chat })
        {
            Panel().ShowRunning(chat);
        }
    }

    AskPanel Panel() => panel ??= new AskPanel(node, () => window?.OpenChatId, OpenInChat, ChooseModel);

    void OpenInChat(string? chat)
    {
        Open();
        window!.OpenChat(chat);
    }

    void ChooseModel()
    {
        Open();
        window!.ShowModelPage();
    }

    void NewChat()
    {
        Open();
        window!.NewChat();
    }
}
