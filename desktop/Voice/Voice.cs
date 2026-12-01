using System.Text.Json;

namespace Xenon;

// Voice is talking with xenon on this computer. Go hears through the
// computer's own mic; this turns the wake word and talking on and off, and
// holds what the screens show of it, on the UI thread. changed comes with
// each change.
sealed class Voice(Action changed)
{
    static readonly string wakeFile = Path.Combine(Node.Home, "wake");

    Bind? xenon;
    string? chat; // the chat on screen, which talking and a wake talk in

    public bool Wake { get; private set; } = File.Exists(wakeFile);
    public bool Talking { get; private set; }

    // Heard is what the person is saying, as Go hears it.
    public string Heard { get; private set; } = "";

    // Line is how hearing gets ready, or why xenon can't hear.
    public string? Line { get; private set; }

    // Woke comes with the chat a wake talks in.
    public event Action<string>? Woke;

    // Joined takes a new Go, which isn't talking yet, and tells it the wake
    // word as the person left it.
    public void Joined(Bind joined)
    {
        xenon = joined;
        Talked(false);
        TellHearing();
    }

    // InChat is the chat on screen now, which talking and a wake talk in
    // from now on.
    public void InChat(string? id)
    {
        if (id == chat)
        {
            return;
        }
        chat = id;
        if (Wake)
        {
            TellHearing();
        }
    }

    public void SetWake(bool on)
    {
        Wake = on;
        Directory.CreateDirectory(Node.Home);
        if (on)
        {
            File.WriteAllText(wakeFile, "");
        }
        else
        {
            File.Delete(wakeFile);
        }
        changed();
        TellHearing();
    }

    public async void Talk(bool on)
    {
        if (await Call("talk", new { chat = chat ?? "", on }) == null)
        {
            Talked(on);
        }
    }

    public void OnEvent(string topic, JsonElement body)
    {
        switch (topic)
        {
            case "hearing":
                Line = body.GetProperty("state").GetString() switch
                {
                    "getting_ready" => Words.Voice.GettingReady(body.GetProperty("percent").GetInt32().ToString()),
                    "failed" => GoJson.Say(body.GetProperty("why")),
                    _ => null,
                };
                break;
            case "heard":
                Heard = body.GetProperty("words").GetString() ?? "";
                break;
            case "woke":
            case "talk":
                var on = topic == "woke" || body.GetProperty("on").GetBoolean();
                if (body.TryGetProperty("why", out var why))
                {
                    Line = GoJson.Say(why.GetString() ?? ""); // the turn heard didn't go
                }
                Talked(on);
                if (topic == "woke" && body.TryGetProperty("chat", out var woke) && woke.GetString() is { Length: > 0 } wokeIn)
                {
                    Woke?.Invoke(wokeIn);
                }
                return;
        }
        changed();
    }

    void Talked(bool on)
    {
        Talking = on;
        Heard = "";
        changed();
    }

    // TellHearing tells Go whether the wake word is on and the chat it talks
    // in; Go opens this computer's mic itself, so it knows the mic doesn't
    // cancel echo.
    void TellHearing() => _ = Call("hearing", new { wake = Wake, chat = chat ?? "" });

    // Call runs a Go call off the UI thread, and answers why Go refused, or
    // null; the refusal shows in Line.
    async Task<string?> Call(string name, object args)
    {
        if (xenon == null)
        {
            return "";
        }
        var why = await xenon.CallAsync(name, args);
        if (why != null)
        {
            Line = GoJson.Say(why);
            changed();
        }
        return why;
    }
}
