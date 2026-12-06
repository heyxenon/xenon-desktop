using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Xenon;

sealed partial class PermissionsPage : UserControl
{
    readonly Action? onContinue;
    readonly Screens screens;
    readonly Node node;

    // With onContinue, the page is the first run's last step, which never
    // blocks: Continue is always there.
    public PermissionsPage(Node node, Screens screens, Action? onContinue = null)
    {
        InitializeComponent();
        this.node = node;
        this.screens = screens;
        this.onContinue = onContinue;
        if (onContinue != null)
        {
            title.Text = Words.Permissions.MayUseComputer;
            next.IsVisible = true;
        }
        openAtLoginOn.IsVisible = Startup.Enabled;
        shareUsageOn.IsVisible = SharesUsage();
        AttachedToVisualTree += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is Window window)
            {
                window.Activated += OnActivated;
            }
            await Check();
        };
        DetachedFromVisualTree += (_, e) =>
        {
            if (e.RootVisual is Window window)
            {
                window.Activated -= OnActivated;
            }
        };
    }

    // The person may have turned a permission on in the desktop's settings
    // while xenon was in the back.
    async void OnActivated(object? sender, EventArgs e) => await Check();

    async Task Check()
    {
        Show(await Reading(), readingOn, readingRow);
        Show(Input.AllowedNow, inputOn, inputRow);
    }

    // A desktop with no accessibility service counts as off.
    static async Task<bool> Reading()
    {
        try
        {
            return await Desktop.Readable();
        }
        catch (Exception)
        {
            return false;
        }
    }

    static void Show(bool on, Control check, Button row)
    {
        check.IsVisible = on;
        row.Classes.Set("off", !on);
    }

    async void OnTurnOnReading(object? sender, RoutedEventArgs e)
    {
        if (!readingRow.Classes.Contains("off"))
        {
            return;
        }
        try
        {
            await Desktop.TurnOnReading();
        }
        catch (Exception)
        {
            // No accessibility service; the row stays off.
        }
        await Check();
    }

    // The desktop shows its own dialog the first time.
    async void OnTurnOnInput(object? sender, RoutedEventArgs e)
    {
        if (!inputRow.Classes.Contains("off"))
        {
            return;
        }
        inputRow.IsEnabled = false;
        await Input.Allowed();
        screens.ShowPresses();
        inputRow.IsEnabled = true;
        await Check();
    }

    void OnContinue(object? sender, RoutedEventArgs e) => onContinue?.Invoke();

    void OnOpenAtLogin(object? sender, RoutedEventArgs e)
    {
        if (Startup.Enabled)
        {
            Startup.Disable();
        }
        else
        {
            Startup.Enable();
        }
        openAtLoginOn.IsVisible = Startup.Enabled;
    }

    // Go keeps the choice, so every start of xenon on this computer hears it.
    bool SharesUsage() => node.Xenon?.Call<JsonElement>("usage", new { }).GetProperty("share").GetBoolean() ?? false;

    void OnShareUsage(object? sender, RoutedEventArgs e)
    {
        node.Xenon?.Call<JsonElement>("usage.share", new { on = !SharesUsage() });
        shareUsageOn.IsVisible = SharesUsage();
    }
}
