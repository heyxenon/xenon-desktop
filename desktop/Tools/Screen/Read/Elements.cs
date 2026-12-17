using System.Text.RegularExpressions;

namespace Xenon;

// Elements holds what the latest screen listed. Its refs (e1, e2, …) name
// the elements until the next screen.
sealed class Elements
{
    // Centre is in screen pixels, where the element tells it. Action is the
    // element's own action, such as a button's press. IsShowing says whether
    // the element is still there and on screen. Ref is its ref on the screen
    // that listed it, such as e5, and Window the id of that screen's window.
    public sealed record Element(string Kind, string Label, (int X, int Y)? Centre, Func<Task>? Action, bool Edit, bool Scroll, Func<Task<bool>> IsShowing)
    {
        public string Ref { get; init; } = "";
        public string Window { get; init; } = "";
    }

    public sealed record View(string InFront, string[] Elements);


    // MostElements bounds one screen, so a huge list or document can't flood the model.
    public const int MostElements = 1_500;
    const int longestLabel = 120;

    // After an action, xenon reads the screen every settleStep until two reads
    // match, for at most settleLimit.
    static readonly TimeSpan settleStep = TimeSpan.FromMilliseconds(120);
    static readonly TimeSpan settleLimit = TimeSpan.FromSeconds(1.5);

    // WaitFor reads the screen every waitStep, for at most waitLimit: often
    // enough to see a change soon after it comes, and long enough for a slow
    // page or dialog to load.
    static readonly TimeSpan waitStep = TimeSpan.FromMilliseconds(500);
    static readonly TimeSpan waitLimit = TimeSpan.FromSeconds(15);

    // open_app checks every openStep whether the new app's window is in
    // front, for at most openLimit: most apps show a window within a few
    // seconds, and a slower one can be waited for with wait_for.
    static readonly TimeSpan openStep = TimeSpan.FromMilliseconds(200);
    static readonly TimeSpan openLimit = TimeSpan.FromSeconds(5);

    // The screen when no window is in front.
    static readonly View emptyScreen = new("", []);

    Dictionary<string, Element> latest = [];

    // Shown is the latest screen, as the model saw it.
    public View? Shown { get; private set; }

    // Read reads the window in front and keeps its elements as the latest screen.
    public async Task<View> Read()
    {
        var screen = await ReadFront();
        if (screen == null)
        {
            throw new InvalidOperationException(Words.Tools.NoWindow);
        }
        return screen;
    }

    // ReadFront reads the window in front, or forgets the latest screen and returns null when there is none.
    async Task<View?> ReadFront()
    {
        var front = await Desktop.Read();
        if (front == null)
        {
            latest = [];
            return null;
        }
        Shown = new(front.Value.Name, Show(front.Value.WindowId, front.Value.Elements));
        return Shown;
    }

    // Settled reads the screen after an action, once it stops changing. An
    // action can close the last window, as alt+f4 does, so no window in front
    // is an answer too: an empty screen.
    public async Task<View> Settled()
    {
        var until = DateTime.UtcNow + settleLimit;
        await Task.Delay(settleStep);
        var screen = await ReadFront() ?? emptyScreen;
        while (DateTime.UtcNow < until)
        {
            await Task.Delay(settleStep);
            var again = await ReadFront() ?? emptyScreen;
            if (Same(again, screen))
            {
                break;
            }
            screen = again;
        }
        return screen;
    }

    // Opened waits until a window other than the one that was in front comes
    // to the front, or until openLimit, then reads the screen once it settles.
    public async Task<View> Opened(string? before)
    {
        var until = DateTime.UtcNow + openLimit;
        while (DateTime.UtcNow < until)
        {
            if (await Desktop.FrontWindowId() != before)
            {
                break;
            }
            await Task.Delay(openStep);
        }
        return await Settled();
    }

    // Look notes what it can't get in screen_error, so a failed look never fails a done action.
    public async Task<Dictionary<string, object>> Look(string? did, string? check = null, Func<Task<View>>? read = null, View? before = null)
    {
        var result = new Dictionary<string, object>();
        if (did != null)
        {
            result["did"] = did;
        }
        if (check != null)
        {
            result["checked"] = check;
        }
        var missing = new List<string>();
        try
        {
            var screen = await (read ?? Settled)();
            result["in_front"] = screen.InFront;
            result["elements"] = screen.Elements;
            if (before != null)
            {
                result["checked"] = Same(screen, before) ? "no visible change" : "the screen changed";
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            missing.Add($"no elements: {e.Message}");
        }
        try
        {
            using var capture = await Desktop.Capture();
            result["picture"] = Picture.Of(capture);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            missing.Add($"no picture: {e.Message}");
        }
        if (missing.Count > 0)
        {
            result["screen_error"] = string.Join("; ", missing);
        }
        return result;
    }

    static bool Same(View one, View other) => one.InFront == other.InFront && one.Elements.SequenceEqual(other.Elements);

    // FindRef takes a ref from the latest screen, such as e12.
    public Element FindRef(string reference)
    {
        if (latest.TryGetValue(reference, out var element))
        {
            return element;
        }
        throw new ArgumentException($"There is no {reference} on the latest screen. Read the screen again.");
    }

    // Find takes a ref from the latest screen, such as e12, or a label on it.
    public Element Find(string target) => IsRef(target) ? FindRef(target) : Labelled(target);

    // IsRef says whether the text is a ref, such as e12, rather than a label.
    public static bool IsRef(string text) => Regex.IsMatch(text, @"^e\d+$");

    // Labelled finds an element of the latest screen by its label: a whole label first, then part of one.
    public Element Labelled(string label)
    {
        var whole = latest.Values.FirstOrDefault(element => element.Label.Equals(label, StringComparison.OrdinalIgnoreCase));
        if (whole != null)
        {
            return whole;
        }
        var part = latest.Values.FirstOrDefault(element => element.Label.Contains(label, StringComparison.OrdinalIgnoreCase));
        if (part != null)
        {
            return part;
        }
        throw new ArgumentException($"Nothing called “{label}” is on the screen.");
    }

    // WaitFor reads the screen until the text is on it, then returns that screen.
    public async Task<View> WaitFor(string text)
    {
        var until = DateTime.UtcNow + waitLimit;
        while (true)
        {
            var screen = await ReadFront();
            if (screen != null && Shows(screen, text))
            {
                return screen;
            }
            if (DateTime.UtcNow >= until)
            {
                throw new TimeoutException($"“{text}” didn't appear within {waitLimit.TotalSeconds} seconds.");
            }
            await Task.Delay(waitStep);
        }
    }

    // Shows is whether the text is in the window's name or an element's line, ignoring case.
    static bool Shows(View screen, string text)
    {
        if (screen.InFront.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        foreach (var line in screen.Elements)
        {
            if (line.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    // Show numbers the elements worth listing, keeps them as the latest
    // screen, and returns one line for each. An element with no label that
    // accepts nothing is only layout, so it isn't listed.
    string[] Show(string window, IEnumerable<Element> elements)
    {
        latest = [];
        var lines = new List<string>();
        foreach (var found in elements)
        {
            var element = found with { Label = OneLine(found.Label) };
            var worthListing = element.Label.Length > 0 || element.Action != null || element.Edit || element.Scroll;
            if (!worthListing)
            {
                continue;
            }
            var reference = $"e{latest.Count + 1}";
            latest[reference] = element with { Ref = reference, Window = window };
            lines.Add(Line(reference, element));
        }
        return [.. lines];
    }

    // Line reads as "e3 push button “OK” invoke".
    static string Line(string reference, Element element)
    {
        var parts = new List<string> { reference, element.Kind };
        if (element.Label.Length > 0)
        {
            parts.Add($"“{element.Label}”");
        }
        var accepts = new List<string>();
        if (element.Action != null)
        {
            accepts.Add("invoke");
        }
        if (element.Edit)
        {
            accepts.Add("edit");
        }
        if (element.Scroll)
        {
            accepts.Add("scroll");
        }
        if (accepts.Count > 0)
        {
            parts.Add(string.Join(",", accepts));
        }
        return string.Join(" ", parts);
    }

    static string OneLine(string label)
    {
        var line = label.ReplaceLineEndings(" ").Trim();
        if (line.Length > longestLabel)
        {
            return line[..longestLabel];
        }
        return line;
    }
}
