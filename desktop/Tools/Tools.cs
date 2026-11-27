using System.Text.Json;

namespace Xenon;

// The tools this app runs. Go describes each to the model, in
// shared/libxenon/tools/catalogue/<group>/<name>.jsonc.
static class Tools
{
    // Needs is what the tool needs granted before it runs. Acts says the tool
    // clicks, types or presses on the screen, which it won't do to a
    // permission prompt.
    record Tool(Func<JsonElement, Task<object>> Run, params Access[] Needs)
    {
        public bool Acts { get; init; }
    }

    // The screen tools share the latest screen; Node will own it once it runs xenon without a window.
    static readonly Elements elements = new();

    static readonly Dictionary<string, Tool> all = new()
    {
        ["device_state"] = new(DeviceState.Run),
        ["do"] = new(new Do(elements).Run, Access.Accessibility),
        ["drag"] = new(new Drag(elements).Run, Access.Accessibility, Access.RemoteDesktop) { Acts = true },
        ["focus_window"] = new(new FocusWindow(elements).Run, Access.Accessibility),
        ["list_apps"] = new(ListApps.Run),
        ["list_windows"] = new(ListWindows.Run, Access.Accessibility),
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

    // Answer runs the call from a "tool" event and returns what Call("result") takes.
    // AllowScreen asks the person whether this screen may be shown on their
    // other devices; the app sets it.
    public static Func<Task<bool>>? AllowScreen { get; set; }

    public static async Task<string> Answer(JsonElement call)
    {
        var id = call.GetProperty("id").GetString();
        try
        {
            var name = call.GetProperty("name").GetString()!;
            // Go asks "allow" before it reads or writes the person's files,
            // which Windows and Linux allow, or before it shows this screen
            // on another device, which the person answers. It isn't a tool in
            // Names, since Go only accepts names its catalogue has.
            if (name == "allow")
            {
                var screen = call.GetProperty("arguments").GetProperty("access").GetString() == "screen";
                if (screen && AllowScreen != null && !await AllowScreen())
                {
                    return JsonSerializer.Serialize(new { id, error = "The person didn't allow it." }, json);
                }
                return JsonSerializer.Serialize(new { id, result = new { } }, json);
            }
            var tool = all[name];
            await RequireAccess(tool);
            if (tool.Acts)
            {
                await PermissionPrompt.RefuseIfInFront();
            }
            var result = await tool.Run(call.GetProperty("arguments"));
            return JsonSerializer.Serialize(new { id, result }, json);
        }
        catch (Exception e)
        {
            return JsonSerializer.Serialize(new { id, error = e.Message }, json);
        }
    }

    // RequireAccess is the one gate before any tool runs: it fails, after asking,
    // unless all the tool needs is granted.
    static async Task RequireAccess(Tool tool)
    {
        foreach (var access in tool.Needs)
        {
            if (!await access.Granted())
            {
                throw new UnauthorizedAccessException(await access.Ask());
            }
        }
    }
}
