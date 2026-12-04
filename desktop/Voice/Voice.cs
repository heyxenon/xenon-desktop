using System.Text.Json;

namespace Xenon;

// Voice is talking with xenon on this computer. Go hears through the
// computer's own mic; this turns the wake word, talking and teaching on and
// off, and holds what the screens show of it, on the UI thread. changed
// comes with each change.
sealed class Voice(Action changed)
{
    static readonly string wakeFile = Path.Combine(Node.Home, "wake");
    static readonly string anyoneFile = Path.Combine(Node.Home, "anyone");
    static readonly string naturalFile = Path.Combine(Node.Home, "natural");

    Bind? xenon;
    string? chat; // the chat on screen, which talking and a wake talk in

    public bool Wake { get; private set; } = File.Exists(wakeFile);
    public bool OnlyMine { get; private set; } = !File.Exists(anyoneFile);
    public bool Natural { get; private set; } = File.Exists(naturalFile);
    public bool Talking { get; private set; }
    public bool Teaching { get; private set; }

    // Heard is what the person is saying, as Go hears it.
    public string Heard { get; private set; } = "";

    // Line is how hearing gets ready, or why xenon can't hear.
    public string? Line { get; private set; }

    // Taught is how teaching xenon the person's voice goes.
    public string? Taught { get; private set; }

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
        Remember(wakeFile, on);
        changed();
        TellHearing();
    }

    public void SetOnlyMine(bool on)
    {
        OnlyMine = on;
        Remember(anyoneFile, !on);
        changed();
        TellHearing();
    }

    public void SetNatural(bool on)
    {
        Natural = on;
        Remember(naturalFile, on);
        changed();
        TellHearing();
    }

    static void Remember(string file, bool on)
    {
        Directory.CreateDirectory(Node.Home);
        if (on)
        {
            File.WriteAllText(file, "");
        }
        else
        {
            File.Delete(file);
        }
    }

    public async void Talk(bool on)
    {
        var why = await Call("talk", new { chat = chat ?? "", on }, quietly: true);
        if (why == null)
        {
            Talked(on);
        }
        TeachFirst(why);
    }

    // Teach starts teaching xenon the person's voice over, or stops, then
    // saying after.
    public async void Teach(bool on, string? after = null)
    {
        if (await Call("teach", new { on }) == null)
        {
            Teaching = on;
            Taught = on ? Words.Voice.TeachSay : after;
            changed();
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
            case "taught":
                var takes = body.GetProperty("takes").GetInt32();
                var of = body.GetProperty("of").GetInt32();
                if (body.TryGetProperty("why", out var notKept))
                {
                    Line = GoJson.Say(notKept); // the take wasn't kept
                }
                if (takes >= of)
                {
                    Teach(false, Words.Voice.Taught);
                    if (Wake)
                    {
                        TellHearing(); // the wake word waited for the person's voice
                    }
                    return;
                }
                Taught = body.TryGetProperty("read", out var read)
                    ? Words.Voice.TeachRead + "\n" + GoJson.Say(read)
                    : Words.Voice.TeachAgain(takes.ToString(), of.ToString());
                break;
        }
        changed();
    }

    void Talked(bool on)
    {
        Talking = on;
        Heard = "";
        changed();
    }

    // TellHearing tells Go whether the wake word is on, the chat it talks
    // in, whether anyone's voice is answered, and whether xenon speaks in
    // the natural voice; Go opens this computer's
    // mic itself, so it knows the mic doesn't cancel echo.
    async void TellHearing()
    {
        if (xenon == null)
        {
            return; // Joined tells it
        }
        TeachFirst(await Call("hearing", new { wake = Wake, chat = chat ?? "", anyone = !OnlyMine, natural = Natural }, quietly: true));
    }

    // TeachFirst shows why Go refused, if it did; with only the person's
    // voice answered, Go waits to wake or talk until it knows their voice,
    // so the wake switch or the mic button teaches it first.
    void TeachFirst(string? why)
    {
        if (why?.Contains("voice.teach_first") == true)
        {
            if (!Teaching)
            {
                Teach(true);
            }
        }
        else if (why != null)
        {
            Line = GoJson.Say(why);
            changed();
        }
    }

    // Call runs a Go call off the UI thread, and answers why Go refused, or
    // null; unless quietly, the refusal shows in Line.
    async Task<string?> Call(string name, object args, bool quietly = false)
    {
        if (xenon == null)
        {
            return "";
        }
        var why = await xenon.CallAsync(name, args);
        if (why != null && !quietly)
        {
            Line = GoJson.Say(why);
            changed();
        }
        return why;
    }
}
