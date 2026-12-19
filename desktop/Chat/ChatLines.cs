using System.Text.Json;

namespace Xenon;

// Each kind's Spoken is what a screen reader says, so it names who said what.
abstract record Line;

sealed record Said(string Text) : Line
{
    public string Spoken => Words.Chat.You(Text);
}

// Stopped marks a reply cut short by Stop.
sealed record Wrote(string Text, bool Stopped = false) : Line
{
    public string Spoken => Stopped ? Words.Chat.XenonStopped(MarkdownView.Plain(Text)) : Words.Chat.XenonSaid(MarkdownView.Plain(Text));
}

sealed record Thought(string Text) : Line;

sealed record Ran(string Tool, string Details) : Line
{
    public string Name => Lines.ToolName(Tool);
    public string Spoken => Details.Length > 0 ? Words.Chat.XenonUsedDetails(Name, Details) : Words.Chat.XenonUsed(Name);
}

// Folds the thinking and tool calls between two replies into one line.
sealed record Work(Line[] Steps) : Line
{
    public string Summary => Steps.OfType<Ran>().Count() is var tools and > 0 ? Words.Chat.Tools(tools) : Words.Chat.Thought;
}

// A queued message, or one still being sent, which can't be taken back yet.
sealed record Waiting(string Id, string Text, string Caption, bool CanTakeBack)
{
    // Names the "Don't send" button after its message, for screen readers.
    public string TakeBackName => Words.Chat.Unqueue(Text);
}

static class Lines
{
    // Folds a thought or tool call into the Work line just before it.
    public static void Add(IList<Line> lines, Line line)
    {
        if (line is Ran)
        {
            ReplyWasThought(lines);
        }
        if (line is not (Thought or Ran))
        {
            lines.Add(line);
        }
        else if (lines.Count > 0 && lines[^1] is Work work)
        {
            lines[^1] = new Work([.. work.Steps, line]);
        }
        else
        {
            lines.Add(new Work([line]));
        }
    }

    // Text written before a tool call is the model at work, not its reply: it
    // folds into the turn's steps.
    static void ReplyWasThought(IList<Line> lines)
    {
        var start = lines.Count;
        while (start > 0 && lines[start - 1] is not Said)
        {
            start--;
        }
        if (!lines.Skip(start).OfType<Wrote>().Any())
        {
            return;
        }
        var steps = new List<Line>();
        while (lines.Count > start)
        {
            var line = lines[start];
            lines.RemoveAt(start);
            if (line is Wrote wrote)
            {
                steps.Add(new Thought(wrote.Text));
            }
            else if (line is Work work)
            {
                steps.AddRange(work.Steps);
            }
        }
        lines.Add(new Work([.. steps]));
    }

    // open_app becomes "Open app".
    public static string ToolName(string tool)
    {
        var words = tool.Replace('_', ' ');
        return words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
    }

    public static IEnumerable<Line> Of(Entry entry)
    {
        var lastText = Array.FindLastIndex(entry.Parts, part => !string.IsNullOrEmpty(part.Text));
        for (var i = 0; i < entry.Parts.Length; i++)
        {
            var part = entry.Parts[i];
            if (part.FunctionCall is { } call)
            {
                yield return new Ran(call.Name, Details(call));
            }
            else if (string.IsNullOrEmpty(part.Text))
            {
                continue;
            }
            else if (entry.Author == "user")
            {
                yield return new Said(part.Text);
            }
            else if (part.Thought)
            {
                yield return new Thought(part.Text);
            }
            else
            {
                yield return new Wrote(part.Text, Stopped: entry.Stopped && i == lastText);
            }
        }
    }

    // Only text and number arguments, as in "pixel, open_app".
    static string Details(ToolCall call)
    {
        var plain = (call.Args ?? []).Values
            .Where(value => value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            .Select(value => value.ToString());
        return string.Join(", ", plain);
    }
}
