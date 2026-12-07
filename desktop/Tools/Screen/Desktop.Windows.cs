using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Patterns;
using FlaUI.UIA3;
using SkiaSharp;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Xenon;

// Desktop reads and drives other apps through Windows UI Automation (FlaUI),
// with every call made on UiAutomation's own thread.
static class Desktop
{
    // Readable is true: UI Automation needs no switch.
    public static Task<bool> Readable() => Task.FromResult(true);

    // Windows has no switch to turn on.
    public static Task TurnOnReading() => Task.CompletedTask;

    // Read returns the foreground window, named as “title” — app, and its
    // elements in reading order, or null when no window is in front.
    public static Task<(string Name, string WindowId, List<Elements.Element> Elements)?> Read() => UiAutomation.Run(ReadFront);

    static (string Name, string WindowId, List<Elements.Element> Elements)? ReadFront(UIA3Automation automation)
    {
        var handle = PInvoke.GetForegroundWindow();
        if (handle.IsNull)
        {
            return null;
        }
        var window = automation.FromHandle(handle);
        var walker = automation.TreeWalkerFactory.GetControlViewWalker();
        var elements = new List<Elements.Element>();
        // The stack walks the tree in reading order, the window itself first,
        // as AT-SPI lists it on Linux, and the walk stops at the cap.
        var next = new Stack<AutomationElement>([window]);
        while (elements.Count < Elements.MostElements && next.TryPop(out var element))
        {
            // Some elements, as some of Paint's, don't support IsOffscreen, and Value throws for them.
            if (!element.Properties.IsOffscreen.ValueOrDefault)
            {
                elements.Add(Element(element));
            }
            foreach (var child in Enumerable.Reverse(Children(walker, element)))
            {
                next.Push(child);
            }
        }
        return (Name(window), IdOf(handle), elements);
    }

    // Children lists an element's children as the walker sees them.
    static List<AutomationElement> Children(ITreeWalker walker, AutomationElement parent)
    {
        var children = new List<AutomationElement>();
        var child = walker.GetFirstChild(parent);
        while (child != null)
        {
            children.Add(child);
            child = walker.GetNextSibling(child);
        }
        return children;
    }

    // The programs that ask the person for permissions: User Account Control
    // and Windows' sign-in prompt for credentials. Settings is one too while
    // it shows xenon's own page.
    static readonly string[] permissionPrompts = ["consent", "CredentialUIBroker"];
    const string settings = "SystemSettings";

    // PermissionPromptInFront says whether the foreground window asks the person for a permission.
    public static async Task<bool> PermissionPromptInFront()
    {
        var app = await FrontApp();
        if (app == null)
        {
            return false;
        }
        if (permissionPrompts.Contains(app, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }
        if (app.Equals(settings, StringComparison.OrdinalIgnoreCase))
        {
            return await ShowsXenon();
        }
        return false;
    }

    // ShowsXenon says whether the foreground window shows xenon's name, as
    // Settings does at the top of xenon's own page.
    static async Task<bool> ShowsXenon()
    {
        var front = await Read();
        if (front == null)
        {
            return false;
        }
        return front.Value.Elements.Any(element => element.Label.Equals("xenon", StringComparison.OrdinalIgnoreCase));
    }

    // FrontApp names the foreground window's app, or is null when no window is in front.
    public static Task<string?> FrontApp() => UiAutomation.Run(FrontAppName);

    // A store app's window, as Settings' is, belongs to ApplicationFrameHost;
    // the app itself is the process of the CoreWindow inside it.
    const string storeAppHost = "ApplicationFrameHost";
    const string storeAppWindow = "Windows.UI.Core.CoreWindow";

    static string? FrontAppName(UIA3Automation automation)
    {
        var handle = PInvoke.GetForegroundWindow();
        if (handle.IsNull)
        {
            return null;
        }
        var window = automation.FromHandle(handle);
        var app = ProcessName(window.Properties.ProcessId.Value);
        if (app != storeAppHost)
        {
            return app;
        }
        var storeApp = window.FindFirstChild(found => found.ByClassName(storeAppWindow));
        if (storeApp == null)
        {
            return app;
        }
        return ProcessName(storeApp.Properties.ProcessId.Value);
    }

    static string ProcessName(int id)
    {
        using var process = Process.GetProcessById(id);
        return process.ProcessName;
    }

    // FrontWindowId tells the foreground window apart from every other, even one
    // with the same title, by its handle, or is null when no window is in front.
    public static Task<string?> FrontWindowId()
    {
        var window = PInvoke.GetForegroundWindow();
        if (window.IsNull)
        {
            return Task.FromResult<string?>(null);
        }
        return Task.FromResult<string?>(IdOf(window));
    }

    static string IdOf(HWND window) => ((nint)window).ToString();

    // InFront names the foreground window as “title” — app, or is null when none is.
    public static Task<string?> InFront() => UiAutomation.Run(FrontName);

    static string? FrontName(UIA3Automation automation)
    {
        var handle = PInvoke.GetForegroundWindow();
        if (handle.IsNull)
        {
            return null;
        }
        return Name(automation.FromHandle(handle));
    }

    // Type types into the focused text field with key presses; clear selects all first.
    public static async Task Type(string text, bool clear)
    {
        var takesText = await UiAutomation.Run(automation => TakesText(automation.FocusedElement()));
        if (!takesText)
        {
            throw new InvalidOperationException(Words.Tools.NoTextField);
        }
        if (clear)
        {
            await Input.SelectAll();
        }
        await Input.Type(text);
    }

    static bool TakesText(AutomationElement element)
    {
        if (element.ControlType is ControlType.Edit or ControlType.Document)
        {
            return true;
        }
        return element.Patterns.Value.TryGetPattern(out var value) && !value.IsReadOnly.Value;
    }

    // Box is where the foreground window is on screen.
    // From Win32, not UI Automation, so the picture still comes when an app's UI Automation fails.
    public static Task<Box> Box()
    {
        PInvoke.GetWindowRect(PInvoke.GetForegroundWindow(), out var box);
        return Task.FromResult(new Box(box.left, box.top, box.right - box.left, box.bottom - box.top));
    }

    // Capture takes a picture of the foreground window, where it is on screen.
    public static async Task<SKBitmap> Capture()
    {
        var box = await Box();
        using var shot = new Bitmap(box.Width, box.Height);
        using (var graphics = Graphics.FromImage(shot))
        {
            graphics.CopyFromScreen(box.X, box.Y, 0, 0, shot.Size);
        }
        // SkiaSharp reads it as a BMP, which needs no compressing.
        using var bmp = new MemoryStream();
        shot.Save(bmp, ImageFormat.Bmp);
        bmp.Position = 0;
        return SKBitmap.Decode(bmp);
    }

    // Windows lists the top-level windows, minimized ones too.
    public static Task<List<OpenWindow>> Windows() => UiAutomation.Run(TopLevelWindows);

    static List<OpenWindow> TopLevelWindows(UIA3Automation automation)
    {
        var windows = new List<OpenWindow>();
        foreach (var window in automation.GetDesktop().FindAllChildren(found => found.ByControlType(ControlType.Window)))
        {
            using var app = Process.GetProcessById(window.Properties.ProcessId.Value);
            windows.Add(new(window.Name, app.ProcessName, Minimized(window), Inoperable(app), () => Raise(window)));
        }
        return windows;
    }

    // Raise brings the window to the front and waits until it's there.
    static async Task Raise(AutomationElement window)
    {
        var title = await UiAutomation.Run(_ => BringToFront(window));
        await OpenWindow.Raised(() => IsForeground(window), title);
    }

    // BringToFront restores the window if it's minimized, brings it to the
    // front, and returns its title.
    static string BringToFront(AutomationElement window)
    {
        if (Minimized(window))
        {
            window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Normal);
        }
        window.SetForeground();
        return window.Name;
    }

    static Task<bool> IsForeground(AutomationElement window) =>
        UiAutomation.Run(_ => (nint)PInvoke.GetForegroundWindow() == window.Properties.NativeWindowHandle.Value);

    static bool Minimized(AutomationElement window)
    {
        if (!window.Patterns.Window.TryGetPattern(out var pattern))
        {
            return false;
        }
        return pattern.WindowVisualState.Value == WindowVisualState.Minimized;
    }

    // Inoperable says why xenon can't operate an app's windows. Windows blocks
    // input to an app running as administrator, and also won't let xenon open
    // its process, which is how this tells.
    static string? Inoperable(Process app)
    {
        try
        {
            _ = app.Handle;
            return null;
        }
        catch (Win32Exception)
        {
            return $"{app.ProcessName} runs as administrator, and Windows blocks input to it from xenon.";
        }
    }

    static string Name(AutomationElement window)
    {
        using var app = Process.GetProcessById(window.Properties.ProcessId.Value);
        return $"“{window.Name}” — {app.ProcessName}";
    }

    static Elements.Element Element(AutomationElement element)
    {
        var kind = element.Properties.LocalizedControlType.ValueOrDefault ?? "";
        var label = element.Properties.Name.ValueOrDefault ?? "";
        var box = element.BoundingRectangle;
        var centre = (box.X + box.Width / 2, box.Y + box.Height / 2);
        var editable = element.Patterns.Value.TryGetPattern(out var value) && !value.IsReadOnly.Value;
        var scrolls = element.Patterns.Scroll.IsSupported;
        return new(kind, label, centre, Action(element), editable, scrolls, () => IsShowing(element));
    }

    // IsShowing says whether the element is still there and on screen.
    static Task<bool> IsShowing(AutomationElement element) =>
        UiAutomation.Run(_ => element.IsAvailable && !element.Properties.IsOffscreen.ValueOrDefault);

    // Action is the element's own action: Invoke for buttons and links, ExpandCollapse for menus and combo boxes.
    static Func<Task>? Action(AutomationElement element)
    {
        var patterns = element.Patterns;
        if (patterns.Invoke.TryGetPattern(out var invoke))
        {
            return () => UiAutomation.Run(_ => invoke.Invoke());
        }
        if (patterns.ExpandCollapse.TryGetPattern(out var expand))
        {
            return () => UiAutomation.Run(_ => Toggle(expand));
        }
        return null;
    }

    static void Toggle(IExpandCollapsePattern expand)
    {
        if (expand.ExpandCollapseState.Value == ExpandCollapseState.Collapsed)
        {
            expand.Expand();
        }
        else
        {
            expand.Collapse();
        }
    }
}
