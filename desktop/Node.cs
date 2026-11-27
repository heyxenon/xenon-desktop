using System.Text.Json;
using Avalonia.Threading;

namespace Xenon;

// Node is this computer on the network. It runs xenon and answers tool calls
// for as long as the app runs, with or without a window.
sealed class Node
{
    public record Peer(string Name, bool Online);

    static readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);

    public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Xenon");

    // Network is the folder Go keeps the network in; its files, the ones
    // people send and share, are in its xenon folder.
    public static readonly string Network = Path.Combine(Home, "network");
    public static readonly string Files = Path.Combine(Network, "xenon");

    public Bind? Xenon { get; private set; }
    public bool HasModel { get; private set; }
    public string? Error { get; private set; }
    public string? Link { get; private set; }
    public string? Name { get; private set; }
    public Peer[] Peers { get; private set; } = [];

    // Started is raised with each new Bind, Changed when the state above changes,
    // and Chatted with the "step" and "done" events.
    public event Action? Started;
    public event Action? Changed;
    public event Action<string, JsonElement>? Chatted;

    // Screened comes with the events about sharing, watching and control,
    // on the UI thread.
    public event Action<string, JsonElement>? Screened;

    // Sharing says the person lets their other devices see this screen;
    // ControlledBy is the device pressing on it now, if any.
    public bool Sharing { get; private set; }

    public string? ControlledBy { get; private set; }

    // Own is the part of this device's state the app shows.
    record Own(bool Sharing, string? ControlledBy);

    public void Start()
    {
        var model = ModelPicker.Saved();
        Bind joining;
        try
        {
            joining = new Bind(Settings(model), (topic, body) => Dispatcher.UIThread.Post(() => OnEvent(topic, body)));
        }
        catch (InvalidOperationException e)
        {
            Fail(e.Message);
            return;
        }
        Xenon = joining;
        HasModel = model != null;
        Started?.Invoke();
        Task.Run(() =>
        {
            try
            {
                joining.Start();
            }
            catch (InvalidOperationException e)
            {
                Dispatcher.UIThread.Post(() => Fail(e.Message));
            }
        });
        Changed?.Invoke();
    }

    // Restart restarts xenon so it picks up a new model.
    public void Restart()
    {
        Name = null;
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
                break;
            case "peers":
                Peers = json.Deserialize<Peer[]>() ?? [];
                break;
            case "state":
                var own = json.Deserialize<Own>(web);
                Sharing = own?.Sharing == true;
                ControlledBy = own?.ControlledBy is { Length: > 0 } by ? by : null;
                break;
            case "encode":
            case "keyframe":
            case "watchers":
            case "unwatched":
            case "watchOpened":
            case "released":
            case "controlAsked":
            case "controlUnasked":
                Screened?.Invoke(topic, json.RootElement.Clone());
                return;
            case "removed":
                Restart(); // signs in again
                return;
            case "step":
            case "done":
                Chatted?.Invoke(topic, json.RootElement);
                return;
            case "tool":
                _ = Answer(json.RootElement.Clone());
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
        var answer = await Tools.Answer(call);
        Xenon?.Call("result", answer);
    }

    static string Settings(ModelPicker.Choice? model) => JsonSerializer.Serialize(new Dictionary<string, object?>
    {
        ["dir"] = Network,
        ["hostname"] = Environment.MachineName.ToLowerInvariant(),
        ["label"] = Environment.MachineName,
        // A computer with a battery of its own is a laptop.
        ["kind"] = DeviceState.HasBattery() ? "laptop" : "desktop",
        ["platform"] = OperatingSystem.IsWindows() ? "windows" : "linux",
        ["zone"] = Zone(),
        ["model"] = model,
        ["tools"] = Tools.Names,
    }, web);

    // Zone returns the local time zone's IANA name, which is what Go expects.
    static string Zone()
    {
        var zone = TimeZoneInfo.Local;
        return zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : "UTC";
    }
}
