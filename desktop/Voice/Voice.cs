using System.Text.Json;

namespace Xenon;

// Voice is talking with xenon on this computer. Go hears through the
// computer's own mic; this turns talking on and off, and holds what the
// screens show of it, on the UI thread. changed comes with each change.
sealed class Voice(Action changed)
{
    Bind? xenon;
    string? chat; // the chat on screen, which talking talks in

    public bool Talking { get; private set; }

    // Heard is what the person is saying, as Go hears it.
    public string Heard { get; private set; } = "";

    // Line is how hearing gets ready, or why xenon can't hear.
    public string? Line { get; private set; }

    // Joined takes a new Go, which isn't talking yet.
    public void Joined(Bind joined)
    {
        xenon = joined;
        Talked(false);
    }

    // InChat is the chat on screen now, which talking talks in from now on.
    public void InChat(string? id)
    {
        chat = id;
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
            case "talk":
                var on = body.GetProperty("on").GetBoolean();
                if (body.TryGetProperty("why", out var why))
                {
                    Line = GoJson.Say(why.GetString() ?? ""); // the turn heard didn't go
                }
                Talked(on);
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
