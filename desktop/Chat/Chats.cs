using System.Text.Json;

namespace Xenon;

// These records mirror the calls and events in core/libxenon/chats/README.md.

// Turn is the last turn this device knows of.
sealed record Chat(string Id, string Title, DateTimeOffset Updated, Turn? Turn)
{
    // A chat that just started has no title yet.
    public string Name => Title.Length > 0 ? Title : Words.Chat.New;
}

sealed record ChatRow(Chat Chat, bool Answering, bool Renaming = false)
{
    public string Name => Chat.Name;
}

// Author is "user" or "xenon"; Stopped marks a reply cut short by Stop.
sealed record Entry(string Id, string Author, DateTimeOffset At, string Device, Part[] Parts, bool Stopped);

sealed record Part(string? Text, bool Thought, ToolCall? FunctionCall);

sealed record ToolCall(string Name, Dictionary<string, JsonElement>? Args);

sealed record Queued(string Id, string Chat, string Text, string From, DateTimeOffset Arrived);

// State is running, done, stopped, failed or away.
sealed record Turn(string Chat, string Device, string State, string? Error)
{
    public bool Running => State == "running";
}

sealed record Sent(string Chat, string Message);

// The bodies of the "history", "step" and "queue" events.
sealed record HistoryNews(string Chat, Entry[] Entries, bool Whole);
sealed record StepNews(string Chat, Part[] Parts);
sealed record QueueNews(string Chat, Queued[] Queue);
