using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Xenon;

// One app for Windows and Linux, with the UI built in code. It keeps running
// in the tray after its window closes, until Quit.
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

sealed class App : Application
{
    readonly Node node = new();
    MainWindow? window;
    Screens? screens;

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (!Directory.Exists(Node.Home))
            {
                Startup.Enable();
            }
            node.Start();
            desktop.Exit += (_, _) => node.Stop();
            screens = new Screens(node);
            ShowScreens(screens);
            ShowTray(desktop);
            _ = Instance.Listen(Open);
            _ = StartGlobalShortcut();
            if (desktop.Args?.Contains(Startup.Background) != true)
            {
                Open();
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    // ShowScreens opens a watch window for each screen watched, asks the
    // person before a device controls this computer or sees its screen, and
    // says why this screen can't be shared.
    static void ShowScreens(Screens screens)
    {
        var asking = new Dictionary<string, Window>();
        screens.Opened += screen => new WatchWindow(screen).Show();
        screens.ControlAsked += async device =>
        {
            var (answer, question) = Question.Ask($"{device} wants to control this computer. It can move the pointer, click and type here.", "Don't allow", $"Always allow {device}", "Allow");
            asking[device] = question;
            var chosen = await answer;
            if (asking.Remove(device))
            {
                await screens.Answer(device, allow: chosen > 0, always: chosen == 1);
            }
        };
        screens.ControlUnasked += device =>
        {
            if (asking.Remove(device, out var question))
            {
                question.Close();
            }
        };
        screens.Failed += why => Question.Ask(why, "Close");
        Tools.AllowScreen = async () => await Question.Ask("Show this computer's screen on your other devices?", "Don't allow", "Allow").Answer == 1;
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
        await GlobalShortcut.Start(() => Dispatcher.UIThread.Post(Open));
        window?.Render();
    }

    void ShowTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var open = new NativeMenuItem("Open xenon");
        open.Click += (_, _) => Open();
        var quit = new NativeMenuItem("Quit xenon");
        quit.Click += (_, _) => desktop.Shutdown();
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(typeof(App).Assembly.GetManifestResourceStream("tray-icon.png")!),
            ToolTipText = "xenon",
            Menu = [open, quit],
        };
        tray.Clicked += (_, _) => Open();
        TrayIcon.SetIcons(this, [tray]);
    }
}
