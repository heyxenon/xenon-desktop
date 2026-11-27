using System.Text.Json;

namespace Xenon;

// do takes several steps in one call. Each step but wait_for is the tool of
// the same name, given its one argument; tap takes a ref or a label.
sealed class Do(Elements elements)
{
    record Step(string Kind, string Value);

    // Run takes the steps in order. A failed step ends the run, and the screen
    // comes back with what failed. So does another app coming to the front,
    // such as an update window, since the steps meant for one app would act
    // on it; only open_app and focus_window bring a new app forward.
    public async Task<object> Run(JsonElement args)
    {
        var steps = Steps(args);
        var tapTargets = TapTargets(steps);
        var front = await Desktop.FrontApp();
        for (var i = 0; i < steps.Count; i++)
        {
            var now = await Desktop.FrontApp();
            if (now != front)
            {
                return await Stopped($"Step {i + 1} stopped: {now ?? "another app"} came to the front.");
            }
            try
            {
                await PermissionPrompt.RefuseIfInFront();
                await Take(steps[i], tapTargets.GetValueOrDefault(i));
            }
            catch (Exception e)
            {
                return await Stopped($"Step {i + 1}, {steps[i].Kind}: {e.Message}");
            }
            if (steps[i].Kind is "open_app" or "focus_window")
            {
                front = await Desktop.FrontApp();
            }
        }
        return await elements.Settled();
    }

    // Stopped returns the screen as it is now, with why the run stopped.
    async Task<object> Stopped(string failure)
    {
        var screen = await elements.Settled();
        return new { screen.InFront, screen.Elements, failure };
    }

    // Steps reads the steps. Each is an object with one property: the step's
    // kind and its value, such as {"tap": "e3"}.
    static List<Step> Steps(JsonElement args)
    {
        var steps = new List<Step>();
        foreach (var step in args.GetProperty("steps").EnumerateArray())
        {
            var property = step.EnumerateObject().First();
            steps.Add(new Step(property.Name, property.Value.GetString()!));
        }
        return steps;
    }

    // TapTargets finds, by step number, the element each tap's ref names on
    // the latest screen. It runs before the first step, because each step
    // reads the screen again and numbers its elements anew.
    Dictionary<int, Elements.Element> TapTargets(List<Step> steps)
    {
        var tapTargets = new Dictionary<int, Elements.Element>();
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].Kind == "tap" && Elements.IsRef(steps[i].Value))
            {
                tapTargets[i] = elements.FindRef(steps[i].Value);
            }
        }
        return tapTargets;
    }

    // Take takes one step. A tap uses the element its ref named, or else finds
    // its label on the screen as it is now, then waits for the screen to
    // settle, as the tap tool does.
    async Task Take(Step step, Elements.Element? tapTarget)
    {
        switch (step.Kind)
        {
            case "tap":
                await Tap.Press(tapTarget ?? elements.Labelled(step.Value));
                await elements.Settled();
                break;
            case "type":
                await new TypeText(elements).Run(Argument("text", step.Value));
                break;
            case "press_key":
                await new PressKey(elements).Run(Argument("key", step.Value));
                break;
            case "scroll":
                await new Scroll(elements).Run(Argument("direction", step.Value));
                break;
            case "open_app":
                await new OpenApp(elements).Run(Argument("app", step.Value));
                break;
            case "focus_window":
                await new FocusWindow(elements).Run(Argument("window", step.Value));
                break;
            case "wait_for":
                await elements.WaitFor(step.Value);
                break;
            default:
                throw new ArgumentException($"{step.Kind} is not a step on desktops.");
        }
    }

    // Argument is the arguments a tool takes, as {"name": "value"}.
    static JsonElement Argument(string name, string value) =>
        JsonSerializer.SerializeToElement(new Dictionary<string, string> { [name] = value });
}
