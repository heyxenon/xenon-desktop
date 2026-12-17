using System.Globalization;
using System.Text.Json;

namespace Xenon;

// Voice is talking with xenon on this computer. Go hears through the
// computer's own mic; this turns the wake word, talking and teaching on and
// off, and holds what the screens show of it, on the UI thread. changed
// comes with each change.
sealed class Voice(Action changed)
{
    // Teaching takes "Hey xenon" this many times, then this many sentences
    // read out, as the word teach_say says.
    public const int Phrases = 3, Sentences = 2;

    static readonly string wakeFile = Path.Combine(Node.Home, "wake");
    static readonly string anyoneFile = Path.Combine(Node.Home, "anyone");
    static readonly string naturalFile = Path.Combine(Node.Home, "natural");

    Bind? xenon;
    string? chat; // the chat on screen, which talking and a wake talk in
    bool wakeWhenTaught; // the wake word waits for teaching to end

    public bool Wake { get; private set; } = File.Exists(wakeFile);
    public bool OnlyMine { get; private set; } = !File.Exists(anyoneFile);
    public bool Natural { get; private set; } = File.Exists(naturalFile);
    public bool Talking { get; private set; }
    public bool Teaching { get; private set; }

    // Speaking is on while the person hears xenon, or will, as Go says.
    public bool Speaking { get; private set; }

    // Known says xenon knows the person's voice, as Go says.
    public bool Known { get; private set; }

    // Ready says hearing is ready; Failed, that it couldn't get ready.
    public bool Ready { get; private set; }
    public bool Failed { get; private set; }

    // TalkingIn is the chat talk is on in.
    public string? TalkingIn { get; private set; }

    // Heard is what the person is saying, as Go hears it.
    public string Heard { get; private set; } = "";

    // Line is how hearing gets ready, or why xenon can't hear.
    public string? Line { get; private set; }

    // NoNatural is why the natural voice doesn't speak.
    public string? NoNatural { get; private set; }

    // Takes is how many takes teaching kept; Read, the sentence to read out
    // next, once the phrases are taught.
    public int Takes { get; private set; }
    public string? Read { get; private set; }

    // Shown is the line under a chat: how hearing is, the words heard, that
    // the person can cut in, or that xenon listens.
    public string? Shown => Line ?? (Heard.Length > 0 ? Heard : !Talking ? null : Speaking ? Words.Voice.CutIn : Words.Voice.Listening);

    // Woke comes with the chat a wake talks in.
    public event Action<string>? Woke;

    // TalksIn comes with the chat talk turned on in, which Go names.
    public event Action<string>? TalksIn;

    // TeachAsked comes when the wake word waits for the person's voice.
    public event Action? TeachAsked;

    // Joined takes a new Go, which isn't talking yet, and tells it the wake
    // word as the person left it.
    public void Joined(Bind joined)
    {
        xenon = joined;
        Ready = Failed = false;
        Talked(false, null);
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
        NoNatural = null;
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

    // Talk turns talk on or off, in the chat on screen unless inChat says.
    public async void Talk(bool on, string? inChat = null)
    {
        Line = null;
        var why = await Call("talk", new { chat = inChat ?? chat ?? "", on }, quietly: true);
        if (why == null)
        {
            Talked(on, on ? inChat ?? chat : null);
        }
        TeachFirst(why);
    }

    // Teach starts teaching xenon the person's voice over, which forgets the
    // voice taught before, or stops.
    public async void Teach(bool on)
    {
        wakeWhenTaught &= on;
        if (!on && !Teaching)
        {
            return;
        }
        if (on)
        {
            Takes = 0;
            Read = null;
            Known = false; // until Go says so again
        }
        if (await Call("teach", new { on }) == null)
        {
            Teaching = on;
            changed();
        }
    }

    public void OnEvent(string topic, JsonElement body)
    {
        switch (topic)
        {
            case "hearing" when body.TryGetProperty("natural", out _) && body.TryGetProperty("why", out var failed):
                NoNatural = GoJson.Say(failed);
                break;
            case "hearing":
                var state = body.GetProperty("state").GetString();
                // Failing once ready is about speaking, or hearing that stopped.
                Ready = state == "ready" || (Ready && state == "failed");
                Failed = state == "failed" && !Ready;
                Line = state switch
                {
                    "getting_ready" => Words.Voice.GettingReady(body.GetProperty("percent").GetInt32().ToString(CultureInfo.CurrentCulture)),
                    "failed" => GoJson.Say(body.GetProperty("why")),
                    _ => null,
                };
                break;
            case "heard":
                Heard = body.GetProperty("words").GetString() ?? "";
                if (Heard.Length > 0)
                {
                    Line = null; // it hears again
                }
                break;
            case "not_owner" when Talking:
                Heard = Words.Voice.NotYou; // in place of the turn that was dropped
                break;
            case "woke":
            case "talk":
                var on = topic == "woke" || body.GetProperty("on").GetBoolean();
                var talkChat = body.TryGetProperty("chat", out var named) ? named.GetString() : null;
                Talked(on, on ? talkChat : null);
                if (body.TryGetProperty("why", out var why))
                {
                    Line = GoJson.Say(why.GetString() ?? ""); // the turn heard didn't go
                    changed();
                }
                if (on && talkChat is { Length: > 0 })
                {
                    (topic == "woke" ? Woke : TalksIn)?.Invoke(talkChat);
                }
                return;
            case "speaking":
                Speaking = body.GetProperty("on").GetBoolean();
                break;
            case "owner":
                Known = body.GetProperty("taught").GetBoolean();
                if (Teaching)
                {
                    Takes = body.GetProperty("takes").GetInt32();
                    if (Known)
                    {
                        Taught();
                    }
                }
                break;
            case "taught":
                Read = body.TryGetProperty("read", out var read) ? GoJson.Say(read) : null;
                Line = body.TryGetProperty("why", out var notKept) ? GoJson.Say(notKept) : null;
                break;
        }
        changed();
    }

    // Taught ends teaching, at once so the hearing told next doesn't end it
    // again, and tells Go the wake word again, which waited for the person's
    // voice.
    void Taught()
    {
        var wake = Wake || wakeWhenTaught;
        Teach(false);
        Teaching = false;
        if (wake)
        {
            SetWake(true);
        }
    }

    // Talked shows talking on or off, whoever turned it; turned on, an old
    // line no longer holds.
    void Talked(bool on, string? inChat)
    {
        if (on && !Talking)
        {
            Line = null;
        }
        Talking = on;
        TalkingIn = inChat;
        Heard = "";
        changed();
    }

    // TellHearing tells Go whether the wake word is on, the chat it talks
    // in, whether anyone's voice is answered, and whether xenon speaks in
    // the natural voice; Go opens this computer's mic itself, so it knows
    // the mic doesn't cancel echo.
    async void TellHearing()
    {
        if (xenon == null)
        {
            return; // Joined tells it
        }
        TeachFirst(await Call("hearing", new { wake = Wake, chat = chat ?? "", anyone = !OnlyMine, natural = Natural }, quietly: true));
    }

    // TeachFirst shows why Go refused, if it did; with only the person's
    // voice answered, Go waits to wake or talk until it knows their voice:
    // the wake word goes off until teaching ends, and TeachAsked asks for it.
    void TeachFirst(string? why)
    {
        if (why?.Contains("voice.teach_first") == true)
        {
            wakeWhenTaught |= Wake;
            Wake = false;
            Remember(wakeFile, false);
            changed();
            TeachAsked?.Invoke();
        }
        else if (why is { Length: > 0 })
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
