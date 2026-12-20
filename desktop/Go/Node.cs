using System.Text.Json;
using System.Threading.Channels;
using Avalonia.Threading;

namespace Xenon;

// State is null while the device is offline.
sealed record Peer(string Name, bool Online, string OS, PeerState? State)
{
    // The device's own label when it has one, else its network name.
    public string Shown => State?.Label is { Length: > 0 } label ? label : Name;

    // ShowsScreen says xenon there can share its screen: an iPhone once its person starts it there.
    public bool ShowsScreen => State?.Platform is "android" or "ios" or "macos" or "windows" or "linux";
}

// Need is Go's "Needs your OK" card: the access a tool waits for, or nulls for none.
sealed record Need(string? Id, string? Access);

// Model is the ID of the model the device answers with, or "" with none;
// Presses says it can press on itself now, so it can be controlled;
// BuddyFor are the devices it presses on as their Bluetooth keyboard.
sealed record PeerState(string Label, string Kind, string? Model, string Platform = "", bool Presses = false, string[]? BuddyFor = null);

// Node is this computer on the network. It runs xenon and answers tool calls
// for as long as the app runs, with or without a window.
sealed partial class Node
{
    public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Xenon");

    // Network is the folder Go keeps the network in, which leaving the
    // network deletes; files people send arrive in Files, outside it.
    public static readonly string Network = Path.Combine(Home, "network");
    public static readonly string Files = Downloads();

    public Bind? Xenon { get; private set; }
    // Model is the model Go started with.
    public Choice? Model { get; private set; }

    // Status is what Go says about who answers, such as "Nothing answers
    // yet.", or null when all is well.
    public string? Status { get; private set; }
    public bool HasModel => Model != null;

    static readonly string welcomedFile = Path.Combine(Home, "welcomed");

    // Welcomed says whether this device has been through the first run.
    public static bool Welcomed => File.Exists(welcomedFile);

    public static void SetWelcomed()
    {
        Directory.CreateDirectory(Home);
        File.WriteAllText(welcomedFile, "");
    }
    public string? Error { get; private set; }
    public string? Link { get; private set; }

    // The tool calls under way, by id, so Go can cancel one. Only the UI thread uses it.
    readonly Dictionary<string, CancellationTokenSource> runningTools = [];
    public string? Name { get; private set; }
    public Need? Need { get; private set; }
    public Peer[] Peers { get; private set; } = [];

    // Shown is how a device's row names it: its label, else its network name.
    public string Shown(string device) => Peers.FirstOrDefault(peer => peer.Name == device)?.Shown ?? device;

    // CanPress says something can press on device now, so it can be
    // controlled: device itself, or this computer or an online device paired
    // with it as its keyboard.
    public bool CanPress(string device) =>
        Peers.Any(peer => peer.Online && peer.Name == device && peer.State?.Presses == true) ||
        buddyFor.Contains(device) ||
        Peers.Any(peer => peer.Online && peer.State?.BuddyFor?.Contains(device) == true);

    // Accounts are the sign-ins to model providers, such as ChatGPT, as Go's
    // "accounts" lists them and its "account" event updates them.
    public Account[] Accounts { get; private set; } = [];

    // Sources are the ways this computer can answer, as Go's "sources" says.
    public Source[] Sources { get; private set; } = [];

    // Local is the model on this computer in use, while there is one.
    public Source? Local => Sources.FirstOrDefault(source => source.InUse && source.Kind == "local");

    // Fallback is a model on this computer to use while the borrowed one in use can't answer: its device is offline, stopped it, or stopped lending it.
    public Source? Fallback => Sources.Any(source => source.InUse && source.Kind == "device" && source.State is "offline" or "stopped" or "notlent")
        ? Sources.FirstOrDefault(source => source.Kind == "local" && !source.NotDownloaded)
        : null;

    // UseFallback answers with Fallback, the way choosing it on the Model page does.
    public async Task UseFallback()
    {
        if (Fallback is { } local)
        {
            await UseModel(new Choice(local.Provider, local.Model));
        }
    }

    // Voice is talking with xenon here; it changes as the rest does.
    public Voice Voice { get; }

    // Providers are Go's "models", read once.
    public Provider[] Providers { get; private set; } = [];

    // Label is what people call this computer.
    public static string Label => Environment.MachineName;

    // A computer with its own battery counts as a laptop.
    public static string Kind => DeviceState.HasBattery() ? "laptop" : "desktop";

    // Started comes with each new Bind, Changed with each state change, and
    // Chatted with each chat event, all on the UI thread.
    public event Action? Started;
    public event Action? Changed;
    public event Action<string, JsonElement>? Chatted;

    // PluginsChanged comes with Go's "plugins" event, as this device's plugins change or run.
    public event Action? PluginsChanged;

    // Screened comes with the events about sharing, watching and control,
    // on the UI thread.
    public event Action<string, JsonElement>? Screened;

    // ControlledBy is the device pressing on this computer now, if any.
    public string? ControlledBy { get; private set; }

    // The devices this computer is paired with as their keyboard.
    string[] buddyFor = [];

    // Own is the part of this device's state the app shows and uses.
    sealed record Own(string? ControlledBy, string[]? BuddyFor);

    // The watches for plugins' events run for the app's life and tell whichever Bind is in use.
    public Node()
    {
        Voice = new(() => Changed?.Invoke());
        Heard.Start(Tell);
        _ = Task.Run(TellGo);
    }

    // Start starts Go off the UI thread, so the window can draw meanwhile.
    public void Start()
    {
        Error = null;
        var model = Choice.Saved();
        Task.Run(() =>
        {
            Bind joining;
            try
            {
                joining = new Bind(Settings(model), (topic, body) => Dispatcher.UIThread.Post(() => OnEvent(topic, body)));
            }
            catch (InvalidOperationException e)
            {
                Dispatcher.UIThread.Post(() => Fail(GoJson.Say(e.Message)));
                return;
            }
            // Ahead of the events Go sent while starting, which need the Bind.
            Dispatcher.UIThread.Post(() => OnStarted(joining, model), DispatcherPriority.Send);
            try
            {
                joining.Start();
            }
            catch (InvalidOperationException e)
            {
                Dispatcher.UIThread.Post(() => Fail(GoJson.Say(e.Message)));
            }
        });
    }

    void OnStarted(Bind started, Choice? model)
    {
        Xenon = started;
        Model = model;
        Started?.Invoke();
        Changed?.Invoke();
        _ = ListSources(); // the chat's Start shows for a model on this computer
        // Go takes the first power it hears as how things are, so it gets the power heard before it started.
        if (power is { } now)
        {
            Tell(now);
        }
    }

    // Power is the power as this computer last heard it.
    Power? power;

    // Heard events wait here to go to Go one at a time, in the order heard.
    readonly Channel<object> queue = Channel.CreateUnbounded<object>(new() { SingleReader = true });

    // Tell queues an event this computer heard, which sets off the plugins waiting for it.
    void Tell(object heard)
    {
        if (heard is Power now)
        {
            power = now;
        }
        queue.Writer.TryWrite(heard);
    }

    // TellGo hands Go each event, after the one before it is in, off the UI
    // thread. Those heard before Go runs are dropped, but for the power, which OnStarted tells again.
    async Task TellGo()
    {
        await foreach (var next in queue.Reader.ReadAllAsync())
        {
            if (Xenon is { } xenon)
            {
                await xenon.CallAsync("plugin.event", next);
            }
        }
    }

    // RunModel starts or stops the model on this computer.
    public async Task RunModel(bool start)
    {
        if (Xenon is { } xenon)
        {
            await Task.Run(() => xenon.Call<JsonElement>(start ? "start_model" : "stop_model", new { }));
        }
    }

    // UseModel switches who answers without restarting xenon; a running turn
    // finishes on the model it started with. Go's reason comes back as the
    // exception's message when it refuses the model, which then isn't saved.
    public async Task UseModel(Choice model)
    {
        if (Xenon is not { } xenon)
        {
            return;
        }
        await Task.Run(() => xenon.Call<JsonElement>("model", model));
        Choice.Save(model);
        Model = model;
        Changed?.Invoke();
    }

    public async Task ListProviders()
    {
        if (Xenon is not { } xenon || Providers.Length > 0)
        {
            return;
        }
        try
        {
            Providers = await Task.Run(() => xenon.Call<Provider[]>("models", new { }));
        }
        catch (InvalidOperationException)
        {
            return; // names show as IDs
        }
        Changed?.Invoke();
    }

    // ReloadProviders asks Go for the providers again, as signing in adds an
    // account's; the list changes only once Go answers, and its error is thrown.
    async Task ReloadProviders(Bind xenon)
    {
        Providers = await Task.Run(() => xenon.Call<Provider[]>("models", new { }));
        Changed?.Invoke();
    }

    // ModelName is a model's name as its provider lists it, or its ID when unknown.
    public string ModelName(string id) =>
        Providers.SelectMany(provider => provider.Models).FirstOrDefault(model => model.Id == id)?.Name ?? id;

    // FirstModelOf is the first model provider lists, or null before the list is loaded.
    public string? FirstModelOf(string provider) =>
        Providers.FirstOrDefault(listed => listed.Id == provider)?.Models.FirstOrDefault()?.Id;

    // WithSize follows text with the size of the model id offered here, if it
    // has one; a no-break space keeps "6.2 GB" on one line. By hand, as .NET
    // has no file-size format, like Android's Formatter or Apple's ByteCountFormatter.
    public string WithSize(string id, string text)
    {
        var size = Providers.FirstOrDefault(provider => provider.Id == "local")?.Models.FirstOrDefault(model => model.Id == id)?.Size ?? 0;
        return size == 0 ? text : Words.Model.WithSize(text, size >= 1_000_000_000 ? $"{size / 1e9:0.0}\u00A0GB" : $"{size / 1e6:0}\u00A0MB");
    }

    // ListAccounts asks Go for the sign-ins, which its "account" event then keeps current.
    public async Task ListAccounts()
    {
        if (Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            Accounts = await Task.Run(() => xenon.Call<Account[]>("accounts", new { }));
        }
        catch (InvalidOperationException)
        {
            return; // the key and the download still work
        }
        Changed?.Invoke();
    }

    // UseAccount signs in to provider's account in the browser, which can take
    // minutes, then answers with the first model its plan offers, which Go
    // lists only once it's signed in. It throws why it couldn't.
    public async Task UseAccount(string provider)
    {
        if (Xenon is not { } xenon)
        {
            return;
        }
        var signedIn = await Task.Run(() => xenon.Call<Account>("account.signIn", new { provider }));
        if (signedIn.Problem is { } why)
        {
            throw new InvalidOperationException(GoJson.Say(why));
        }
        await ReloadProviders(xenon);
        if (FirstModelOf(provider) is not { } first)
        {
            throw new InvalidOperationException(Words.Account.SignInFailed(signedIn.Name));
        }
        await UseModel(new Choice(provider, first));
    }

    // CancelSignIn ends the sign-in under way, as when the person gives up on
    // its browser page; it may have ended already.
    public async Task CancelSignIn(string provider)
    {
        if (Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            await Task.Run(() => xenon.Call<JsonElement>("account.cancel", new { provider }));
        }
        catch (InvalidOperationException)
        {
            // The sign-in had ended already.
        }
    }

    // EndpointPresets are the servers xenon fills the form in for, such as Ollama.
    public async Task<EndpointPreset[]> EndpointPresets() =>
        Xenon is { } xenon ? await xenon.CallAsync<EndpointPreset[]>("endpoint.presets", new { }) : [];

    // EndpointModels are the models the server lists, none when it doesn't. Go's
    // reason for a wrong URL or key comes back as the exception's message.
    public async Task<string[]> EndpointModels(EndpointForm form) =>
        Xenon is { } xenon ? await xenon.CallAsync<string[]>("endpoint.models", form) : [];

    // AddEndpoint has Go check and keep the server, then answers with its model.
    public async Task AddEndpoint(EndpointForm form)
    {
        if (Xenon is { } xenon)
        {
            var added = await xenon.CallAsync<AddedEndpoint>("endpoint.add", form);
            await UseModel(new Choice(added.Provider, added.Model));
        }
    }

    // RemoveSource signs out of an account, forgets a provider's key or server, or
    // deletes a model downloaded here; Go refuses the one in use.
    public async Task RemoveSource(Source source)
    {
        if (Xenon is { } xenon)
        {
            await Task.Run(() => xenon.Call<JsonElement>("source.remove", new { id = source.Id }));
        }
    }

    // ListSources asks Go for the sources, which its "sources" event then keeps current.
    public async Task ListSources()
    {
        if (Xenon is not { } xenon)
        {
            return;
        }
        try
        {
            Sources = await Task.Run(() => xenon.Call<Source[]>("sources", new { }));
        }
        catch (InvalidOperationException)
        {
            return; // the page shows what it had
        }
        Changed?.Invoke();
    }

    // Restart starts xenon again, to sign in again.
    public void Restart()
    {
        Name = null;
        Link = null;
        Xenon?.Stop();
        Start();
    }

    public void Stop() => Xenon?.Stop();

    void OnEvent(string topic, string body)
    {
        using var json = JsonDocument.Parse(body);
        switch (topic)
        {
            case "link":
                Link = json.RootElement.GetProperty("link").GetString();
                break;
            case "up":
                Link = null;
                Name = json.RootElement.GetProperty("Name").GetString();
                Voice.Joined(Xenon!);
                break;
            case "peers":
                Peers = json.Deserialize<Peer[]>(GoJson.Options) ?? [];
                break;
            case "sources":
                Sources = json.Deserialize<Source[]>(GoJson.Options) ?? [];
                break;
            case "plugins":
                PluginsChanged?.Invoke();
                return;
            case "account":
                var account = json.Deserialize<Account>(GoJson.Options)!;
                Accounts = [.. Accounts.Where(known => known.Provider != account.Provider), account];
                break;
            case "status":
                Status = json.RootElement.TryGetProperty("word", out _) ? GoJson.Say(json.RootElement) : null;
                break;
            case "state":
                var own = json.Deserialize<Own>(GoJson.Options);
                ControlledBy = own?.ControlledBy is { Length: > 0 } by ? by : null;
                buddyFor = own?.BuddyFor ?? [];
                break;
            case "encode":
            case "keyframe":
            case "watchers":
            case "unwatched":
            case "watchOpened":
            case "released":
                Screened?.Invoke(topic, json.RootElement.Clone());
                return;
            case "removed":
                Restart(); // signs in again
                return;
            case "chats":
            case "history":
            case "step":
            case "turn":
            case "queue":
                Chatted?.Invoke(topic, json.RootElement);
                return;
            case "hearing":
            case "heard":
            case "woke":
            case "talk":
            case "taught":
            case "not_owner":
                Voice.OnEvent(topic, json.RootElement);
                return;
            case "tool":
                _ = Answer(json.RootElement.Clone());
                return;
            case "need":
                Need = json.Deserialize<Need>(GoJson.Options);
                if (global::Xenon.Access.Named(Need?.Access) is { } access)
                {
                    _ = access.NotifyIfAway();
                }
                break;
            case "open_url":
                // Go's sign-in page, which only the app can bring to the front.
                Browser.Open(new Uri(json.RootElement.GetProperty("url").GetString()!));
                return;
            case "cancel_tool":
                // Nothing waits for the call's result any more, as when its turn was stopped.
                runningTools.GetValueOrDefault(json.RootElement.GetProperty("id").GetString()!)?.Cancel();
                return;
        }
        Changed?.Invoke();
    }

    void Fail(string message)
    {
        Error = message;
        Changed?.Invoke();
    }

    async Task Answer(JsonElement call)
    {
        var id = call.GetProperty("id").GetString()!;
        using var stop = new CancellationTokenSource();
        runningTools[id] = stop;
        var answer = await Tools.Answer(call, this, stop.Token);
        runningTools.Remove(id);
        // A stopped call answers too: Go holds the device's actor until it does.
        Xenon?.Call("result", answer);
    }

    static string Settings(Choice? model) => JsonSerializer.Serialize(new Dictionary<string, object?>
    {
        ["dir"] = Network,
        ["files"] = Files,
        ["hostname"] = Environment.MachineName.ToLowerInvariant(),
        ["label"] = Label,
        ["kind"] = Kind,
        ["platform"] = OperatingSystem.IsWindows() ? "windows" : "linux",
        // A computer with Bluetooth can be another device's keyboard, mouse
        // and touchscreen, and an iPhone's doorbell; Go says which devices it
        // can be one for.
        ["buddy"] = Radio.Present,
        ["touch"] = Radio.Present,
        ["doorbell"] = Radio.Present,
        ["zone"] = Zone(),
        ["model"] = model,
        ["tools"] = Tools.Names,
        ["hears"] = Heard.Kinds,
        ["noticeReply"] = Notices.CanReply,
        ["version"] = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3),
        ["language"] = System.Globalization.CultureInfo.CurrentUICulture.Name,
        ["source"] = "direct",
        ["libs"] = AppContext.BaseDirectory, // llama-server for local models, packed next to the app
    }, GoJson.Options);

    // Zone returns the local time zone's IANA name, which is what Go expects.
    static string Zone()
    {
        var zone = TimeZoneInfo.Local;
        return zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : "UTC";
    }
}
