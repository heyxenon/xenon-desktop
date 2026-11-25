using System.Text.Json;

namespace Xenon;

// The tools this app runs. Go describes each to the model, in
// shared/libxenon/tools/catalogue/<group>/<name>.jsonc.
static class Tools
{
    // Needs is what the tool needs granted before it runs.
    record Tool(Func<JsonElement, Task<object>> Run, params Access[] Needs);

    // The screen tools share the latest screen; Node will own it once it runs xenon without a window.
    static readonly Elements elements = new();

    static readonly Dictionary<string, Tool> all = new()
    {
        ["device_state"] = new(DeviceState.Run),
        ["do"] = new(new Do(elements).Run, Access.Accessibility),
        ["drag"] = new(new Drag(elements).Run, Access.Accessibility, Access.RemoteDesktop),
        ["focus_window"] = new(new FocusWindow(elements).Run, Access.Accessibility),
        ["list_apps"] = new(ListApps.Run),
        ["list_windows"] = new(ListWindows.Run, Access.Accessibility),
        ["open_app"] = new(new OpenApp(elements).Run, Access.Accessibility),
        ["press_key"] = new(new PressKey(elements).Run, Access.Accessibility, Access.RemoteDesktop),
        ["run_command"] = new(RunCommand.Run),
        ["screen"] = new(new ReadScreen(elements).Run, Access.Accessibility, Access.RemoteDesktop),
        ["scroll"] = new(new Scroll(elements).Run, Access.Accessibility, Access.RemoteDesktop),
        ["tap"] = new(new Tap(elements).Run, Access.Accessibility),
        ["tap_at"] = new(new TapAt(elements).Run, Access.Accessibility, Access.RemoteDesktop),
        ["type"] = new(new TypeText(elements).Run, Access.Accessibility),
        ["wait_for"] = new(new WaitFor(elements).Run, Access.Accessibility),
        ["zoom"] = new(new Zoom(elements).Run, Access.Accessibility, Access.RemoteDesktop),
    };

    static readonly JsonSerializerOptions json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static IEnumerable<string> Names => all.Keys;

    // Answer runs the call from a "tool" event and returns what Call("result") takes.
    public static async Task<string> Answer(JsonElement call)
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
            var tool = all[name];
            await RequireAccess(tool);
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
