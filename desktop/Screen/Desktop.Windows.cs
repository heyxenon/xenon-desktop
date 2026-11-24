using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Patterns;
using FlaUI.UIA3;
using Windows.Win32;

namespace Xenon;

// Desktop reads and drives other apps through Windows UI Automation (FlaUI).
static class Desktop
{
    static readonly UIA3Automation automation = new();

    // Readable is true: UI Automation needs no switch.
    public static Task<bool> Readable() => Task.FromResult(true);

    // Read returns the foreground window, named as “title” — app, and its elements in reading order.
    public static Task<(string Name, List<Elements.Element> Elements)> Read()
    {
        var window = automation.FromHandle(PInvoke.GetForegroundWindow());
        var elements = new List<Elements.Element>();
        // The window itself comes first, as AT-SPI lists it on Linux.
        foreach (var element in window.FindAllDescendants().Prepend(window))
        {
            if (elements.Count == Elements.MostElements)
            {
                break;
            }
            if (!element.IsOffscreen)
            {
                elements.Add(Element(element));
            }
        }
        return Task.FromResult((Name(window), elements));
    }

    // Type types into the focused text field with key presses; clear selects all first.
    public static Task Type(string text, bool clear)
    {
        if (!TakesText(automation.FocusedElement()))
        {
            throw new InvalidOperationException(Elements.NoTextField);
        }
        if (clear)
        {
            Input.SelectAll();
        }
        Input.Type(text);
        return Task.CompletedTask;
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
    public static Task<Box> Box()
    {
        var window = automation.FromHandle(PInvoke.GetForegroundWindow());
        var box = window.BoundingRectangle;
        return Task.FromResult(new Box(box.X, box.Y, box.Width, box.Height));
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
        return new(kind, label, centre, Action(element), editable, scrolls);
    }

    // Action is the element's own action: Invoke for buttons and links, ExpandCollapse for menus and combo boxes.
    static Func<Task>? Action(AutomationElement element)
    {
        var patterns = element.Patterns;
        if (patterns.Invoke.TryGetPattern(out var invoke))
        {
            return () => Task.Run(invoke.Invoke);
        }
        if (patterns.ExpandCollapse.TryGetPattern(out var expand))
        {
            return () => Task.Run(() => Toggle(expand));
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
