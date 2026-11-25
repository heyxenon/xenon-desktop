using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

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
            ShowTray(desktop);
            _ = Instance.Listen(Open);
            if (desktop.Args?.Contains(Startup.Background) != true)
            {
                Open();
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    void Open()
    {
        window ??= new MainWindow(node);
        window.Show();
        window.Activate();
    }

    void ShowTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var open = new NativeMenuItem("Open xenon");
        open.Click += (_, _) => Open();
        var quit = new NativeMenuItem("Quit xenon");
        quit.Click += (_, _) => desktop.Shutdown();
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(typeof(App).Assembly.GetManifestResourceStream("icon.png")!),
            ToolTipText = "xenon",
            Menu = [open, quit],
        };
        tray.Clicked += (_, _) => Open();
        TrayIcon.SetIcons(this, [tray]);
    }
}
