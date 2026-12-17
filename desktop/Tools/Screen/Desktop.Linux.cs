using System.Text;
using SkiaSharp;
using Tmds.DBus.Protocol;
using Xenon.DBus;

namespace Xenon;

// Desktop reads and drives other apps through the Linux accessibility bus
// (AT-SPI), which works on X11 and Wayland alike for apps that support it.
static class Desktop
{
    // AccessibleObject is one object on the accessibility bus: an app, a
    // window or an element.
    sealed record AccessibleObject(DBusService Service, string Path)
    {
        public Accessible Accessible => Service.CreateAccessible(Path);
        public DBus.Action Action => Service.CreateAction(Path);
        public Component Component => Service.CreateComponent(Path);
        public Text Text => Service.CreateText(Path);
        public EditableText EditableText => Service.CreateEditableText(Path);
        // App is the app the node belongs to: its root object, on the same bus name.
        public DBus.Application App => Service.CreateApplication(rootPath);
    }

    // Seen is what one call round tells about a node. States is AT-SPI's
    // state set: one bit per State.
    sealed record Seen(string Role, string Name, ulong States, string[] Interfaces)
    {
        public bool Has(State state) => (States & 1UL << (int)state) != 0;
        public bool Can(string iface) => Interfaces.Contains("org.a11y.atspi." + iface);
    }

    enum State { Active = 1, Editable = 7, Focused = 12, Iconified = 15, Showing = 25 }

    // The actions that click an element, as a tap does on Android and the
    // Mac: a button's press, a link's jump, a menu's open. "Toggle" and
    // "Select" only change an element's state: Qt's list items offer
    // "Toggle", which selects an item without the app hearing a click, so an
    // element with only those is clicked at its centre instead.
    static readonly string[] invoking = ["click", "press", "activate", "jump", "open"];

    // AT-SPI's code for places on the screen, rather than within the window.
    const uint screenCoordinates = 0;

    // An app that stops answering would hang every screen read, so each call
    // to an app gets callLimit, and an app or element that misses it is skipped.
    static readonly TimeSpan callLimit = TimeSpan.FromSeconds(1);

    // Every app, and the registry that lists them, has its root object here.
    const string rootPath = "/org/a11y/atspi/accessible/root";

    // The accessibility bus is a bus of its own, found through the session
    // bus. Xenon connects on first use, and again after a failed attempt or
    // after the bus goes away, as it does when it restarts.
    static Task<DBusConnection>? connecting;
    static readonly Lock connectingLock = new();

    // Readable is the desktop's accessibility switch; apps show their elements only while it's on.
    public static Task<bool> Readable() => Launcher().CreateStatus("/org/a11y/bus").GetIsEnabledAsync();

    // Sets the same switch as the desktop's accessibility settings.
    public static Task TurnOnReading() => Launcher().CreateStatus("/org/a11y/bus").SetIsEnabledAsync(true);

    static DBusService Launcher() => new(DBusConnection.Session, "org.a11y.Bus");

    // Connection returns the connection, connecting again when there is none.
    static Task<DBusConnection> Connection()
    {
        lock (connectingLock)
        {
            if (connecting == null || connecting.IsFaulted || connecting.IsCanceled)
            {
                connecting = Connect();
            }
            return connecting;
        }
    }

    static async Task<DBusConnection> Connect()
    {
        var address = await Launcher().CreateBus("/org/a11y/bus").GetAddressAsync();
        var bus = new DBusConnection(address);
        await bus.ConnectAsync();
        _ = ForgetWhenGone(bus);
        return bus;
    }

    // ForgetWhenGone drops the connection once the bus closes it, so the next read connects again.
    static async Task ForgetWhenGone(DBusConnection bus)
    {
        await bus.DisconnectedAsync();
        lock (connectingLock)
        {
            // Forget it only if a newer connection hasn't replaced it.
            if (connecting != null && connecting.IsCompletedSuccessfully && connecting.Result == bus)
            {
                connecting = null;
            }
        }
    }

    // Read returns the active window, named as “title” — app, with its id, as
    // FrontWindowId gives it, and its shown elements in reading order, or null
    // when no window is active.
    public static async Task<(string Name, string WindowId, List<Elements.Element> Elements)?> Read()
    {
        var front = await Front();
        if (front == null)
        {
            return null;
        }
        var (window, name, _) = front.Value;
        meant = front;
        var scale = await Scale(window);
        var elements = new List<Elements.Element>();
        await foreach (var (node, seen) in Walk(window).Take(Elements.MostElements))
        {
            try
            {
                var element = await Element(node, seen, scale);
                if (!OnlyLaysOut(element))
                {
                    elements.Add(element);
                }
            }
            catch (TimeoutException)
            {
                // The element stopped answering part way; leave it out.
            }
        }
        return (name, IdOf(window), elements);
    }

    // OnlyLaysOut says whether an element is a panel or filler that accepts
    // nothing. Toolkits wrap controls in many of those just to place them, and
    // Avalonia names each after its class, "Border" or "StackPanel", so they
    // would bury the controls on the screen.
    static bool OnlyLaysOut(Elements.Element element) =>
        element.Kind is "panel" or "filler" && element.Action == null && !element.Edit && !element.Scroll;

    // The programs that ask the person for permissions: polkit's
    // authentication agents, and the desktop portal's dialogs. GNOME Shell
    // shows its own polkit and portal dialogs, and a settings app is a prompt
    // while it shows xenon's own page.
    static readonly string[] polkitAgents = ["polkit-gnome-authentication-agent-1", "polkit-kde-authentication-agent-1", "lxpolkit"];
    static readonly string[] portalDialogs = ["xdg-desktop-portal-gnome", "xdg-desktop-portal-kde", "xdg-desktop-portal-gtk"];
    const string gnomeShell = "gnome-shell";
    static readonly string[] settingsApps = ["gnome-control-center", "systemsettings", "systemsettings5"];

    // The roles of a table or tree of items, as a file chooser lists files in.
    static readonly string[] itemTableRoles = ["table", "tree table", "tree grid", "tree"];

    // PermissionPromptInFront says whether the active window asks the person for a permission.
    public static async Task<bool> PermissionPromptInFront()
    {
        var front = await Front();
        if (front == null)
        {
            return false;
        }
        var window = front.Value.Window;
        var program = await Program(window);
        if (polkitAgents.Contains(program))
        {
            return true;
        }
        if (portalDialogs.Contains(program))
        {
            return !await ChoosesFiles(window);
        }
        if (program == gnomeShell)
        {
            // The shell's one window is its stage, which holds its dialogs.
            return await Shows(window, seen => seen.Role is "dialog" or "alert");
        }
        if (settingsApps.Contains(program))
        {
            return await Shows(window, seen => seen.Name.Equals("xenon", StringComparison.OrdinalIgnoreCase));
        }
        return false;
    }

    // Program names the program that shows the window, from its command line.
    // App names can't be used: apps set their own, often in the person's language.
    static async Task<string> Program(AccessibleObject window)
    {
        var id = await ProcessId(window.Service.Name);
        var commandLine = await File.ReadAllTextAsync($"/proc/{id}/cmdline");
        return Path.GetFileName(commandLine.Split('\0')[0]);
    }

    // ProcessId asks the accessibility bus which process owns an app's bus name.
    static async Task<uint> ProcessId(string busName)
    {
        var bus = await Connection();
        MessageBuffer request;
        using (var writer = bus.GetMessageWriter())
        {
            writer.WriteMethodCallHeader("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus",
                "GetConnectionUnixProcessID", "s", MessageFlags.None);
            writer.WriteString(busName);
            request = writer.CreateMessage();
        }
        return await bus.CallMethodAsync(request, (message, _) => message.GetBodyReader().ReadUInt32(), null);
    }

    // ChoosesFiles says whether a portal window is a file chooser, which isn't
    // a permission prompt. GTK 3 marks its file chooser with a role of its
    // own, "file chooser". Otherwise the window must show a table or tree of
    // items and a field to type a name or a place into. The portal's access
    // dialogs and its screen and window choosers have neither, KDE's showing
    // screens as a list or grid of pictures, so everything else from the
    // portal is refused. Roles and states tell them apart in every language,
    // where titles are translated. Checked against GTK 3 and GTK 4: GTK 3's
    // open and save dialogs pass, and GTK 4's save dialogs; GTK 4's open
    // dialogs have no such role and show no field until a place is typed, so
    // they are refused until a safe sign turns up, as print and "open with"
    // dialogs may be, which leaves them to the person.
    static async Task<bool> ChoosesFiles(AccessibleObject window)
    {
        var listsItems = false;
        var takesText = false;
        await foreach (var (_, seen) in Walk(window).Take(Elements.MostElements))
        {
            if (seen.Role == "file chooser")
            {
                return true;
            }
            listsItems = listsItems || itemTableRoles.Contains(seen.Role);
            takesText = takesText || seen.Has(State.Editable);
            if (listsItems && takesText)
            {
                return true;
            }
        }
        return false;
    }

    // Shows says whether one of the window's showing elements matches. Each of
    // its AT-SPI calls has the usual time limit.
    static async Task<bool> Shows(AccessibleObject window, Func<Seen, bool> matches)
    {
        await foreach (var (_, seen) in Walk(window).Take(Elements.MostElements))
        {
            if (matches(seen))
            {
                return true;
            }
        }
        return false;
    }

    // FrontApp names the app whose window is active, or is null when none is.
    public static async Task<string?> FrontApp()
    {
        var front = await Front();
        return front?.App;
    }

    // FrontWindowId tells the active window apart from every other, even one
    // with the same title, by its app's bus name and its path, or is null when
    // no window is active.
    public static async Task<string?> FrontWindowId()
    {
        var front = await Front();
        if (front == null)
        {
            return null;
        }
        return IdOf(front.Value.Window);
    }

    static string IdOf(AccessibleObject window) => window.Service.Name + window.Path;

    // InFront names the active window as “title” — app, or is null when none is.
    public static async Task<string?> InFront()
    {
        var front = await Front();
        return front?.InFront;
    }

    // Type inserts through the field itself, which works on Wayland too, and
    // types keys only when the field stayed as it was, so the text never lands twice.
    public static async Task<string?> Type(string text, bool clear, CancellationToken stop)
    {
        var field = await FocusedField();
        if (clear)
        {
            await field.EditableText.SetTextContentsAsync("");
        }
        var before = await Held(field);
        var inserted = true;
        try
        {
            await Insert(field, text);
        }
        catch (DBusErrorReplyException)
        {
            inserted = false;
        }
        var held = await Landed(field, before, stop);
        // An unreadable field can't show the insert failed, so only a refused insert falls back.
        if (before == null ? !inserted : held == before)
        {
            await Input.Type(text);
            held = await Landed(field, before, stop);
        }
        return held;
    }

    // Landed reads the field until it changes, for up to landWait: a slow app takes text late.
    static async Task<string?> Landed(AccessibleObject field, string? before, CancellationToken stop)
    {
        var until = DateTime.UtcNow + landWait;
        var held = await Held(field);
        while (held != null && held == before && DateTime.UtcNow < until)
        {
            await Task.Delay(checkStep, stop);
            held = await Held(field);
        }
        return held;
    }

    static readonly TimeSpan landWait = TimeSpan.FromSeconds(1.5);
    static readonly TimeSpan checkStep = TimeSpan.FromMilliseconds(100);

    // Held is null when the field won't give its text, as some refuse AT-SPI's Text.
    static async Task<string?> Held(AccessibleObject field)
    {
        try
        {
            return await WithinCallLimit(field.Text.GetTextAsync(0, -1));
        }
        catch (DBusErrorReplyException)
        {
            return null;
        }
    }

    static async Task<AccessibleObject> FocusedField()
    {
        var front = await Front();
        if (front == null)
        {
            throw new InvalidOperationException(Words.Tools.NoWindow);
        }
        await foreach (var (node, seen) in Walk(front.Value.Window))
        {
            if (seen.Has(State.Focused) && seen.Has(State.Editable))
            {
                return node;
            }
        }
        throw new InvalidOperationException(Words.Tools.NoTextField);
    }

    // Insert inserts text at the caret and moves the caret past it.
    static async Task Insert(AccessibleObject field, string text)
    {
        var caret = await field.Text.GetCaretOffsetAsync();
        await field.EditableText.InsertTextAsync(caret, text, await LengthFor(field, text));
        // Offsets count characters, not UTF-16 units.
        var after = caret + text.EnumerateRunes().Count();
        try
        {
            await field.Text.SetCaretOffsetAsync(after);
        }
        catch (DBusErrorReplyException e) when (e.ErrorName == "org.freedesktop.DBus.Error.NotSupported")
        {
            // GTK 4 can't set the caret, but it already moved it past what it inserted.
        }
    }

    // LengthFor is the text's length as the field's toolkit counts it. Qt
    // counts UTF-16 units and cuts the text to that length, so -1 inserts
    // nothing; GTK and the other ATK toolkits count UTF-8 bytes.
    static async Task<int> LengthFor(AccessibleObject field, string text)
    {
        var toolkit = await field.App.GetToolkitNameAsync();
        if (toolkit == "Qt")
        {
            return text.Length;
        }
        return Encoding.UTF8.GetByteCount(text);
    }

    // Box is the area tap_at, drag and zoom take their places across, in the
    // pixels input uses. Under X11 it is the active window. Wayland doesn't
    // tell apps where windows are, so there it is the screen xenon shares
    // through the portal, and the picture shows the whole screen too.
    public static async Task<Box> Box()
    {
        if (Portal.OnWayland)
        {
            return await FromStream(() => ScreenStream.Area());
        }
        return X11.ActiveWindow() ?? throw new InvalidOperationException(Words.Tools.NoWindow);
    }

    // Capture takes a picture of the box.
    public static async Task<SKBitmap> Capture()
    {
        if (Portal.OnWayland)
        {
            return await FromStream(() => ScreenStream.Picture());
        }
        var box = await Box();
        return await Cursor.OutOfSight(() => X11.Capture(box));
    }

    // FromStream makes a ScreenStream call. ScreenStream starts GStreamer the
    // first time it's used, which fails when GStreamer isn't installed, so
    // the person hears what to install rather than how .NET failed.
    static async Task<T> FromStream<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (TypeInitializationException)
        {
            throw new InvalidOperationException(
                "xenon can't see the screen on Wayland: GStreamer isn't installed (libgstreamer1.0-0 and libgstreamer-plugins-base1.0-0).");
        }
    }

    // Windows lists every app's windows.
    public static async Task<List<OpenWindow>> Windows()
    {
        var windows = new List<OpenWindow>();
        await foreach (var (app, window, seen) in TopLevel())
        {
            var minimized = seen.Has(State.Iconified);
            windows.Add(new(seen.Name, app, minimized, null, () => Raise(window, seen.Name)));
        }
        return windows;
    }

    // Raise brings the window to the front. Under X11 xenon asks the window
    // manager, as a taskbar does, since GTK and Qt windows refuse AT-SPI's
    // request to take focus. Wayland lets no app raise another's window, so
    // there xenon can only make that request, which most windows refuse.
    static async Task Raise(AccessibleObject window, string title)
    {
        var askedWindowManager = !Portal.OnWayland && X11.Activate(title);
        if (!askedWindowManager)
        {
            await window.Component.GrabFocusAsync();
        }
        try
        {
            await OpenWindow.Raised(() => IsInFront(window), title);
        }
        catch (InvalidOperationException) when (Portal.OnWayland)
        {
            throw new InvalidOperationException(Words.Tools.WaylandFront(title));
        }
    }

    static async Task<bool> IsInFront(AccessibleObject window)
    {
        var front = await Front();
        return front != null && front.Value.Window == window;
    }

    // meant is the window the latest screen read, so tools act where the model looked.
    static (AccessibleObject Window, string InFront, string App)? meant;

    // Front is the active window, or the window the latest screen read while
    // one of xenon's own is active: the person asks from those about the
    // window behind.
    static async Task<(AccessibleObject Window, string InFront, string App)?> Front()
    {
        var active = await Active();
        if (active != null && await IsOurs(active.Value.Window))
        {
            return meant;
        }
        return active;
    }

    static async Task<(AccessibleObject Window, string InFront, string App)?> Active()
    {
        await foreach (var (app, window, seen) in TopLevel())
        {
            if (seen.Has(State.Active))
            {
                return (window, $"“{seen.Name}” — {app}", app);
            }
        }
        return null;
    }

    static async Task<bool> IsOurs(AccessibleObject window) => await ProcessId(window.Service.Name) == Environment.ProcessId;

    // Acting fails before any input when the target can't come forward, so nothing lands elsewhere.
    public static async Task<Box> Acting()
    {
        var target = meant ?? await Front() ?? throw new InvalidOperationException(Words.Tools.NoWindow);
        var active = await Active();
        if (active?.Window != target.Window)
        {
            var title = (await Describe(target.Window)).Name;
            await Raise(target.Window, title);
        }
        return await Box();
    }

    // TopLevel visits each app's windows, with the app's name.
    static async IAsyncEnumerable<(string App, AccessibleObject Window, Seen Seen)> TopLevel()
    {
        foreach (var app in await Children(await Root()))
        {
            foreach (var window in await WindowsOf(app))
            {
                yield return window;
            }
        }
    }

    // WindowsOf describes one app's windows, or none if the app doesn't answer in time.
    static async Task<List<(string App, AccessibleObject Window, Seen Seen)>> WindowsOf(AccessibleObject app)
    {
        var windows = new List<(string App, AccessibleObject Window, Seen Seen)>();
        try
        {
            var name = await WithinCallLimit(app.Accessible.GetNameAsync());
            foreach (var window in await Children(app))
            {
                windows.Add((name, window, await Describe(window)));
            }
        }
        catch (TimeoutException)
        {
            return [];
        }
        return windows;
    }

    // Root is the registry's root node, whose children are the apps.
    static async Task<AccessibleObject> Root()
    {
        var registry = new DBusService(await Connection(), "org.a11y.atspi.Registry");
        return new AccessibleObject(registry, rootPath);
    }

    // Walk visits a window's shown elements, in reading order. It pushes each
    // node's children last first, so they come off the stack first to last.
    // A node that doesn't answer in time is skipped with its children, and so
    // is a hidden one, except a viewport: GTK 3 marks a viewport hidden once
    // it scrolls more than its own height, while the rows in it still show.
    static async IAsyncEnumerable<(AccessibleObject Node, Seen Seen)> Walk(AccessibleObject window)
    {
        var next = new Stack<AccessibleObject>([window]);
        while (next.TryPop(out var node))
        {
            var seen = await DescribeOrNull(node);
            if (seen == null)
            {
                continue;
            }
            var shown = node == window || seen.Has(State.Showing);
            if (!shown && seen.Role != "viewport")
            {
                continue;
            }
            if (shown)
            {
                yield return (node, seen);
            }
            foreach (var child in Enumerable.Reverse(await ChildrenOrNone(node)))
            {
                next.Push(child);
            }
        }
    }

    // DescribeOrNull is Describe, or null when the node doesn't answer within callLimit.
    static async Task<Seen?> DescribeOrNull(AccessibleObject node)
    {
        try
        {
            return await Describe(node);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }

    // ChildrenOrNone is Children, or none when the node doesn't answer within callLimit.
    static async Task<List<AccessibleObject>> ChildrenOrNone(AccessibleObject node)
    {
        try
        {
            return await Children(node);
        }
        catch (TimeoutException)
        {
            return [];
        }
    }

    static async Task<Elements.Element> Element(AccessibleObject node, Seen seen, double scale)
    {
        (int X, int Y)? centre = null;
        if (seen.Can("Component"))
        {
            centre = await Centre(node, scale);
        }
        Func<Task>? action = null;
        if (seen.Has(State.Editable))
        {
            // Tapping a text field focuses it; its own action would submit it.
            action = () => Focus(node, centre);
        }
        else if (seen.Can("Action"))
        {
            var index = await InvokingAction(node);
            if (index != null)
            {
                action = () => node.Action.DoActionAsync(index.Value);
            }
        }
        var label = await Label(node, seen);
        var editable = seen.Has(State.Editable);
        var scrolls = seen.Role == "scroll pane";
        return new(seen.Role, label, centre, action, editable, scrolls, () => IsShowing(node));
    }

    // IsShowing says whether the element is still there and on screen.
    static async Task<bool> IsShowing(AccessibleObject node)
    {
        try
        {
            return (await Describe(node)).Has(State.Showing);
        }
        catch (DBusExceptionBase)
        {
            // Its app or the element itself has gone.
            return false;
        }
    }

    // Centre is the middle of the element, in screen pixels.
    static async Task<(int X, int Y)> Centre(AccessibleObject node, double scale)
    {
        var (x, y, width, height) = await WithinCallLimit(node.Component.GetExtentsAsync(screenCoordinates));
        return ((int)((x + width / 2.0) * scale), (int)((y + height / 2.0) * scale));
    }

    // Scale is how many screen pixels one of the app's AT-SPI pixels covers.
    // Under X11, an app scaled to 200%, as GTK 3 is with GDK_SCALE=2, gives
    // AT-SPI places in its own pixels, half the screen's, while input uses the
    // screen's. Comparing the window's width in both gives the scale. Under
    // Wayland it is 1, since there the X server doesn't see the window.
    static async Task<double> Scale(AccessibleObject window)
    {
        if (Portal.OnWayland)
        {
            return 1;
        }
        var onScreen = X11.ActiveWindow();
        if (onScreen == null)
        {
            return 1;
        }
        int width;
        try
        {
            (_, _, width, _) = await WithinCallLimit(window.Component.GetExtentsAsync(screenCoordinates));
        }
        catch (TimeoutException)
        {
            // The app isn't answering; its elements will be left out anyway.
            return 1;
        }
        if (width <= 0)
        {
            return 1;
        }
        // AT-SPI's window takes in the window manager's frame and X11's
        // doesn't, so the ratio is rounded to a quarter, the finest step
        // toolkits scale by.
        return Math.Round(onScreen.Width / (double)width * 4) / 4;
    }

    // Focus focuses an element. GTK 4's text fields can't take focus that
    // way, so those get a click instead.
    static async Task Focus(AccessibleObject node, (int X, int Y)? centre)
    {
        try
        {
            await node.Component.GrabFocusAsync();
        }
        catch (DBusErrorReplyException e) when (e.ErrorName == "org.freedesktop.DBus.Error.NotSupported")
        {
            if (centre == null)
            {
                throw;
            }
            await Input.Click(centre.Value);
        }
    }

    // Label is the element's name, or the start of its text when it has none, as a text field does.
    static async Task<string> Label(AccessibleObject node, Seen seen)
    {
        if (seen.Name.Length > 0 || !seen.Can("Text"))
        {
            return seen.Name;
        }
        return await WithinCallLimit(node.Text.GetTextAsync(0, 200));
    }

    static async Task<Seen> Describe(AccessibleObject node)
    {
        var accessible = node.Accessible;
        var role = await WithinCallLimit(accessible.GetRoleNameAsync());
        var name = await WithinCallLimit(accessible.GetNameAsync());
        var interfaces = await WithinCallLimit(accessible.GetInterfacesAsync());
        // The state set comes as two 32-bit words, low word first.
        var words = await WithinCallLimit(accessible.GetStateAsync());
        var states = words[0] | (ulong)words[1] << 32;
        return new(role, name, states, interfaces);
    }

    // InvokingAction returns the index of the action that presses the element, if it has one.
    static async Task<int?> InvokingAction(AccessibleObject node)
    {
        var count = await WithinCallLimit(node.Action.GetNActionsAsync());
        for (var i = 0; i < count; i++)
        {
            var name = await WithinCallLimit(node.Action.GetNameAsync(i));
            // Qt names its button action "Press", GTK "click"; the case differs by toolkit.
            if (invoking.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return null;
    }

    static async Task<List<AccessibleObject>> Children(AccessibleObject node)
    {
        var bus = await Connection();
        var children = new List<AccessibleObject>();
        foreach (var (name, path) in await WithinCallLimit(node.Accessible.GetChildrenAsync()))
        {
            children.Add(new AccessibleObject(new DBusService(bus, name), path));
        }
        return children;
    }

    // WithinCallLimit waits for an app's answer for at most callLimit, then throws TimeoutException.
    static Task<T> WithinCallLimit<T>(Task<T> call) => call.WaitAsync(callLimit);
}
