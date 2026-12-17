using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Patterns;
using FlaUI.UIA3;
using SkiaSharp;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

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
        var handle = Front();
        if (handle.IsNull)
        {
            return null;
        }
        meant = handle;
        var window = automation.FromHandle(handle);
        var elements = new List<Elements.Element>();
        // One cached snapshot of the window, the window itself first, in
        // reading order. An element whose app fails to tell a property is
        // left out, not the whole read.
        using (Snapshot(automation).Activate())
        {
            var all = window.FindAll(TreeScope.Subtree, new PropertyCondition(automation.PropertyLibrary.Element.IsControlElement, true));
            foreach (var element in all)
            {
                if (elements.Count >= Elements.MostElements)
                {
                    break;
                }
                try
                {
                    if (!element.Properties.IsOffscreen.ValueOrDefault)
                    {
                        elements.Add(Element(element));
                    }
                }
                catch (Exception e) when (e is COMException or FlaUI.Core.Exceptions.FlaUIException)
                {
                }
            }
        }
        return (Name(window), IdOf(handle), elements);
    }

    // Snapshot is what a read takes from each element in one call to the
    // app, rather than one call for each property.
    static CacheRequest Snapshot(UIA3Automation automation)
    {
        var snapshot = new CacheRequest { TreeScope = TreeScope.Element };
        var element = automation.PropertyLibrary.Element;
        foreach (var property in new[] { element.Name, element.LocalizedControlType, element.BoundingRectangle, element.IsOffscreen, element.ControlType, automation.PropertyLibrary.Value.IsReadOnly })
        {
            snapshot.Add(property);
        }
        var patterns = automation.PatternLibrary;
        foreach (var pattern in new[] { patterns.InvokePattern, patterns.TogglePattern, patterns.SelectionItemPattern, patterns.ExpandCollapsePattern, patterns.ValuePattern, patterns.ScrollPattern })
        {
            snapshot.Add(pattern);
        }
        return snapshot;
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
        var handle = Front();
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
        var window = Front();
        if (window.IsNull)
        {
            return Task.FromResult<string?>(null);
        }
        return Task.FromResult<string?>(IdOf(window));
    }

    static string IdOf(HWND window) => ((nint)window).ToString(CultureInfo.CurrentCulture);

    // InFront names the foreground window as “title” — app, or is null when none is.
    public static Task<string?> InFront() => UiAutomation.Run(FrontName);

    static string? FrontName(UIA3Automation automation)
    {
        var handle = Front();
        if (handle.IsNull)
        {
            return null;
        }
        return Name(automation.FromHandle(handle));
    }

    // Type types keys, which every app takes, and sets the field's value only
    // when the field stayed as it was, so the text never lands twice.
    public static async Task<string?> Type(string text, bool clear, CancellationToken stop)
    {
        var field = await UiAutomation.Run(automation => automation.FocusedElement());
        if (!await UiAutomation.Run(_ => TakesText(field)))
        {
            throw new InvalidOperationException(Words.Tools.NoTextField);
        }
        var before = clear ? "" : await UiAutomation.Run(_ => Held(field));
        if (clear && !await UiAutomation.Run(_ => TrySetValue(field, "")))
        {
            await Input.SelectAll();
        }
        await TypeKeys(text, stop);
        var held = await Landed(field, before, text, stop);
        if (held != null && held == before && await UiAutomation.Run(_ => TrySetValue(field, before + text)))
        {
            held = await Landed(field, before, text, stop);
        }
        return held;
    }

    // Landed reads the field until it holds the text or changes, for up to
    // landWait: a slow app takes typed keys late.
    static async Task<string?> Landed(AutomationElement field, string? before, string text, CancellationToken stop)
    {
        var until = DateTime.UtcNow + landWait;
        var held = await UiAutomation.Run(_ => Held(field));
        while (held != null && held == before && DateTime.UtcNow < until)
        {
            await Task.Delay(checkStep, stop);
            held = await UiAutomation.Run(_ => Held(field));
        }
        return held;
    }

    static readonly TimeSpan landWait = TimeSpan.FromSeconds(1.5);
    static readonly TimeSpan checkStep = TimeSpan.FromMilliseconds(100);

    // Held is the text a field holds, by its value or its text, or null when it tells neither.
    static string? Held(AutomationElement field)
    {
        try
        {
            if (field.Patterns.Value.TryGetPattern(out var value))
            {
                return value.Value.Value;
            }
            if (field.Patterns.Text.TryGetPattern(out var document))
            {
                return document.DocumentRange.GetText(-1);
            }
        }
        catch (Exception e) when (e is COMException or FlaUI.Core.Exceptions.PropertyNotSupportedException)
        {
        }
        return null;
    }

    // TrySetValue sets a plain text field's value, and says whether it could.
    static bool TrySetValue(AutomationElement field, string text)
    {
        if (field.ControlType != ControlType.Edit || !field.Patterns.Value.TryGetPattern(out var value) || value.IsReadOnly.Value)
        {
            return false;
        }
        try
        {
            value.SetValue(text);
            return true;
        }
        catch (COMException)
        {
            return false;
        }
    }

    // TypeKeys types a few characters at a time and stops when another window
    // takes the front, so the rest never lands there.
    static async Task TypeKeys(string text, CancellationToken stop)
    {
        var target = PInvoke.GetForegroundWindow();
        var typed = 0;
        foreach (var chunk in text.Chunk(typingChunk))
        {
            stop.ThrowIfCancellationRequested();
            var front = PInvoke.GetForegroundWindow();
            if (front != target)
            {
                throw new InvalidOperationException(Words.Tools.FocusMoved(typed.ToString(CultureInfo.CurrentCulture), text.Length.ToString(CultureInfo.CurrentCulture), Title(front)));
            }
            await Input.Type(new string(chunk));
            typed += chunk.Length;
        }
    }

    // typingChunk is how many characters go between two checks of the front window.
    const int typingChunk = 16;

    static bool TakesText(AutomationElement element)
    {
        if (element.ControlType is ControlType.Edit or ControlType.Document)
        {
            return true;
        }
        return element.Patterns.Value.TryGetPattern(out var value) && !value.IsReadOnly.Value;
    }

    // Box is where the window the tools act on is on screen.
    // From Win32, not UI Automation, so the picture still comes when an app's UI Automation fails.
    public static Task<Box> Box()
    {
        var target = Target();
        if (target.IsNull)
        {
            throw new InvalidOperationException(Words.Tools.NoWindow);
        }
        PInvoke.GetWindowRect(target, out var box);
        return Task.FromResult(new Box(box.left, box.top, box.right - box.left, box.bottom - box.top));
    }

    // meant is the window the latest screen read, so tools act where the model looked.
    static HWND meant;

    // Target is the window the tools act on: the one the latest screen read,
    // while it is open, else the one in front.
    static HWND Target() => PInvoke.IsWindow(meant) && PInvoke.IsWindowVisible(meant) ? meant : Front();

    // Front is the window in front, leaving out xenon's own, as the overlay or
    // the quick-ask panel: the person asks from those about the window behind.
    static HWND Front()
    {
        var window = PInvoke.GetForegroundWindow();
        while (!window.IsNull && !IsAppWindow(window))
        {
            window = PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_HWNDNEXT);
        }
        return window;
    }

    // IsAppWindow says whether a window is one a person works in: shown, not a
    // tool window, not hidden by Windows (cloaked), and not xenon's own.
    static unsafe bool IsAppWindow(HWND window)
    {
        if (!PInvoke.IsWindowVisible(window) || PInvoke.GetWindowTextLength(window) == 0)
        {
            return false;
        }
        var style = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        if (style.HasFlag(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW))
        {
            return false;
        }
        uint cloaked = 0;
        PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint));
        if (cloaked != 0)
        {
            return false;
        }
        PInvoke.GetWindowThreadProcessId(window, out var pid);
        return pid != Environment.ProcessId;
    }

    // Acting fails before any input when the target can't come forward, so nothing lands elsewhere.
    public static async Task<Box> Acting()
    {
        var target = Target();
        if (target.IsNull)
        {
            throw new InvalidOperationException(Words.Tools.NoWindow);
        }
        var front = PInvoke.GetForegroundWindow();
        if (front == target)
        {
            return await Box();
        }
        // A minimised window's box is off screen until it is restored.
        if (PInvoke.IsIconic(target))
        {
            PInvoke.ShowWindow(target, SHOW_WINDOW_CMD.SW_RESTORE);
        }
        var box = await Box();
        // Windows lets the process that made the latest input take the front.
        await Input.PointTo(box.Centre);
        PInvoke.SetForegroundWindow(target);
        for (var i = 0; i < raiseTries && PInvoke.GetForegroundWindow() != target; i++)
        {
            await Task.Delay(raiseStep);
        }
        if (PInvoke.GetForegroundWindow() != target)
        {
            throw new InvalidOperationException(Words.Tools.NotTarget(Title(front), Title(target)));
        }
        return await Box();
    }

    // A window brought forward comes within raiseTries checks raiseStep apart.
    const int raiseTries = 10;
    static readonly TimeSpan raiseStep = TimeSpan.FromMilliseconds(100);

    // Title is a window's title, or its app's name when it has none.
    static string Title(HWND window)
    {
        var title = new char[PInvoke.GetWindowTextLength(window) + 1];
        var length = PInvoke.GetWindowText(window, title);
        if (length > 0)
        {
            return new string(title, 0, length);
        }
        PInvoke.GetWindowThreadProcessId(window, out var pid);
        return ProcessName((int)pid);
    }

    // Capture takes a picture of the window the tools act on, where it is on screen.
    // The cursor overlay is hidden for it: Windows keeps that window out of
    // captures as a black area, not as what is under it.
    public static async Task<SKBitmap> Capture()
    {
        var box = await Box();
        return await Cursor.OutOfSight(() => Copy(box));
    }

    static SKBitmap Copy(Box box)
    {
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
        var box = element.Properties.BoundingRectangle.ValueOrDefault;
        var centre = (box.X + box.Width / 2, box.Y + box.Height / 2);
        var editable = element.Patterns.Value.TryGetPattern(out var value) && !value.IsReadOnly.ValueOrDefault;
        var scrolls = element.Patterns.Scroll.TryGetPattern(out _);
        return new(kind, label, centre, Action(element), editable, scrolls, () => IsShowing(element));
    }

    // IsShowing says whether the element is still there and on screen.
    static Task<bool> IsShowing(AutomationElement element) =>
        UiAutomation.Run(_ => element.IsAvailable && !element.Properties.IsOffscreen.ValueOrDefault);

    // Action is the element's own action: Invoke for buttons and links,
    // Toggle for check boxes, SelectionItem for list items and tabs,
    // ExpandCollapse for menus and combo boxes.
    static Func<Task>? Action(AutomationElement element)
    {
        var patterns = element.Patterns;
        if (patterns.Invoke.TryGetPattern(out var invoke))
        {
            return () => UiAutomation.Run(_ => invoke.Invoke());
        }
        if (patterns.Toggle.TryGetPattern(out var toggle))
        {
            return () => UiAutomation.Run(_ => toggle.Toggle());
        }
        if (patterns.SelectionItem.TryGetPattern(out var item))
        {
            return () => UiAutomation.Run(_ => item.Select());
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
