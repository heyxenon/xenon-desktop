using System.Text.Json;

namespace Xenon;

// These records mirror the calls and events in shared/libxenon/chats/README.md.

// Turn is the last turn this device knows of.
record Chat(string Id, string Title, DateTimeOffset Updated, Turn? Turn)
{
    // A chat that just started has no title yet.
    public string Name => Title.Length > 0 ? Title : Words.Chat.New;
}

record ChatRow(Chat Chat, bool Answering, bool Renaming = false)
{
    public string Name => Chat.Name;
}

// Author is "user" or "xenon"; Stopped marks a reply cut short by Stop.
record Entry(string Id, string Author, DateTimeOffset At, string Device, Part[] Parts, bool Stopped);

record Part(string? Text, bool Thought, ToolCall? FunctionCall);

record ToolCall(string Name, Dictionary<string, JsonElement>? Args);

record Queued(string Id, string Chat, string Text, string From, DateTimeOffset Arrived);

// State is running, done, stopped, failed or away.
record Turn(string Chat, string Device, string State, string? Error)
{
    public bool Running => State == "running";
}

record Sent(string Chat, string Message);

// The bodies of the "history", "step" and "queue" events.
record HistoryNews(string Chat, Entry[] Entries, bool Whole);
record StepNews(string Chat, Part[] Parts);
record QueueNews(string Chat, Queued[] Queue);
