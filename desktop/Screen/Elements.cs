namespace Xenon;

// Elements holds what the latest screen listed. Its refs (e1, e2, …) name
// the elements until the next screen.
sealed class Elements
{
    // Centre is in screen pixels, where the element tells it. Action is the
    // element's own action, such as a button's press.
    public record Element(string Kind, string Label, (int X, int Y)? Centre, Func<Task>? Action, bool Edit, bool Scroll);

    public record View(string InFront, string[] Elements);

    public const string NoWindow = "No window is in front that xenon can read.";

    // MostElements bounds one screen, so a huge list or document can't flood the model.
    public const int MostElements = 1_500;
    const int longestLabel = 120;

    Dictionary<string, Element> latest = [];

    // Read reads the window in front and keeps its elements as the latest screen.
    public async Task<View> Read()
    {
        var (name, elements) = await Desktop.Read();
        return new(name, Show(elements));
    }

    // Show numbers the elements worth listing, keeps them as the latest
    // screen, and returns one line for each. An element with no label that
    // accepts nothing is only layout, so it isn't listed.
    string[] Show(IEnumerable<Element> elements)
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
            latest[reference] = element;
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
