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
        if (Instance.Knock())
        {
            return;
        }
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }
}

sealed partial class App : Application
{
    readonly Node node = new();
    MainWindow? window;
    Screens? screens;
    AskPanel? panel;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // A device that chose a model before the first run existed has been through it.
            if (!Node.Welcomed && ModelPicker.Saved() != null)
            {
                Node.SetWelcomed();
            }
            node.Start();
            desktop.Exit += (_, _) => node.Stop();
            screens = new Screens(node);
            ScreenWindows.Attach(screens);
            // The tray icon and the node's events keep the Tray alive.
            new Tray(node, screens, Open, () => Ask(), NewChat, () => desktop.Shutdown());
            _ = Instance.Listen(Open);
            _ = StartGlobalShortcut();
            if (desktop.Args?.Contains(Startup.Background) != true)
            {
                Open();
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    // Open brings xenon's window to the front, ready to type a message.
    void Open()
    {
        if (window == null)
        {
            window = new MainWindow(node, screens!);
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
        window.FocusInput();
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
        window!.ShowModelPicker();
    }

    void NewChat()
    {
        Open();
        window!.NewChat();
    }
}
