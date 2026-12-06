using System.Text.Json;
using Avalonia;
using Avalonia.Threading;

namespace Xenon;

// The tools this app runs. Go describes each to the model, in
// shared/libxenon/tools/catalogue/<group>/<name>.jsonc.
static class Tools
{
    // Needs is what the tool needs granted before it runs. Acts says the tool
    // clicks, types or presses on the screen, which it won't do to a
    // permission prompt. Run stops when its token is cancelled.
    record Tool(Func<JsonElement, CancellationToken, Task<object>> Run, params Access[] Needs)
    {
        public bool Acts { get; init; }

        // A quick tool just runs to the end.
        public Tool(Func<JsonElement, Task<object>> run, params Access[] needs) : this((args, _) => run(args), needs) { }
    }

    // The screen tools share the latest screen; Node will own it once it runs xenon without a window.
    static readonly Elements elements = new();

    static readonly Dictionary<string, Tool> all = new()
    {
        ["device_state"] = new(DeviceState.Run),
        ["do"] = new(new Do(elements).Run, Access.Accessibility),
#if !WINDOWS
        // Linux only, as the catalogue says: Windows lets no app set Do Not Disturb.
        ["do_not_disturb"] = new(DoNotDisturb.Run),
#endif
        ["drag"] = new(new Drag(elements).Run, Access.Accessibility, Access.RemoteDesktop) { Acts = true },
        ["focus_window"] = new(new FocusWindow(elements).Run, Access.Accessibility),
        ["list_apps"] = new(ListApps.Run),
        ["list_windows"] = new(ListWindows.Run, Access.Accessibility),
        ["lock_screen"] = new(LockScreen.Run),
        ["media"] = new(Media.Run),
        ["open_app"] = new(new OpenApp(elements).Run, Access.Accessibility),
        ["press_key"] = new(new PressKey(elements).Run, Access.Accessibility, Access.RemoteDesktop) { Acts = true },
        ["run_command"] = new(RunCommand.Run),
        ["screen"] = new(new ReadScreen(elements).Run, Access.Accessibility, Access.RemoteDesktop),
        ["scroll"] = new(new Scroll(elements).Run, Access.Accessibility, Access.RemoteDesktop) { Acts = true },
        ["tap"] = new(new Tap(elements).Run, Access.Accessibility) { Acts = true },
        ["tap_at"] = new(new TapAt(elements).Run, Access.Accessibility, Access.RemoteDesktop) { Acts = true },
        ["type"] = new(new TypeText(elements).Run, Access.Accessibility) { Acts = true },
        ["wait_for"] = new(new WaitFor(elements).Run, Access.Accessibility),
        ["zoom"] = new(new Zoom(elements).Run, Access.Accessibility, Access.RemoteDesktop) { Acts = true },
    };

    static readonly JsonSerializerOptions json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static IEnumerable<string> Names => all.Keys;

    // Answer runs the call from a "tool" event and returns what Call("result")
    // takes; stop is cancelled once Go no longer waits for it.
    public static async Task<string> Answer(JsonElement call, CancellationToken stop)
    {
        var id = call.GetProperty("id").GetString();
        try
        {
            var name = call.GetProperty("name").GetString()!;
            // Go asks "allow", e.g. for {"access": "files"}, before it reads or
            // writes the person's files. Windows and Linux ask no permission
            // for that, so the answer is always yes. It isn't a tool in Names,
            // since Go only accepts names its catalogue has.
            if (name == "allow")
            {
                return JsonSerializer.Serialize(new { id, result = new { } }, json);
            }
            // Go asks "granted" {"accesses":[…]} which of them are granted, while it asks the person for them.
            if (name == "granted")
            {
                var granted = await Granted(call.GetProperty("arguments").GetProperty("accesses"));
                return JsonSerializer.Serialize(new { id, result = granted }, json);
            }
            // Go asks "ask" for the person's yes, as before it removes a plugin; it isn't a tool either.
            if (name == "ask")
            {
                var yes = await Ask(call.GetProperty("arguments"), stop);
                return JsonSerializer.Serialize(new { id, result = new { yes } }, json);
            }
            var tool = all[name];
            await RequireAccess(tool);
            if (tool.Acts)
            {
                await PermissionPrompt.RefuseIfInFront();
            }
            var result = await tool.Run(call.GetProperty("arguments"), stop);
            return JsonSerializer.Serialize(new { id, result }, json);
        }
        catch (Exception e)
        {
            return JsonSerializer.Serialize(new { id, error = e.Message }, json);
        }
    }

    // Ask shows Go's question, {"question","yes"} as two words, over xenon's
    // window, which it brings up first, since xenon may be in the tray.
    static async Task<bool> Ask(JsonElement args, CancellationToken stop)
    {
        // A newer question answers this one no; Go's own cancel closes only this one.
        using var mine = CancellationTokenSource.CreateLinkedTokenSource(stop);
        asking?.Cancel();
        asking = mine;
        try
        {
            return await Dispatcher.UIThread.InvokeAsync(() =>
            {
                var owner = ((App)Application.Current!).Front();
                var question = GoJson.Say(args.GetProperty("question"));
                return Dialog.Ask(owner, question, null, GoJson.Say(args.GetProperty("yes")), mine.Token);
            });
        }
        finally
        {
            if (asking == mine)
            {
                asking = null;
            }
        }
    }

    // Asking is the question showing; Go's calls come on the UI thread, so one at a time.
    static CancellationTokenSource? asking;

    // RequireAccess is the one gate before any tool runs. It fails with what
    // the tool lacks as {"needs":[…]}, which Go asks the person for.
    static async Task RequireAccess(Tool tool)
    {
        var lacking = new List<string>();
        foreach (var access in tool.Needs)
        {
            if (!await access.Granted())
            {
                lacking.Add(access.What);
            }
        }
        if (lacking.Count > 0)
        {
            throw new UnauthorizedAccessException(JsonSerializer.Serialize(new { needs = lacking }));
        }
    }

    // Granted answers for the accesses this app knows, by name; Go counts the rest as granted.
    static async Task<Dictionary<string, bool>> Granted(JsonElement names)
    {
        var granted = new Dictionary<string, bool>();
        foreach (var name in names.EnumerateArray())
        {
            if (Access.Named(name.GetString()) is { } access)
            {
                granted[access.What] = await access.Granted();
            }
        }
        return granted;
    }
}
