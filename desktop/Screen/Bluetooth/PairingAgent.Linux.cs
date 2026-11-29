using Tmds.DBus.Protocol;
using Xenon.DBus;
using Xenon.DBus.Served;

namespace Xenon;

// PairingAgent answers BlueZ's pairing questions while a Pair from xenon
// runs, so the device being paired is the only one that asks the person.
// It says it has no screen or keys, which makes that a plain Pair, and
// accepts: the person asked for this pairing in xenon.
sealed class PairingAgent : DBusHandler, IAgent1Handler
{
    const string path = "/dev/xenon/agent";

    readonly AgentManager1 manager;

    PairingAgent(DBusConnection bus) : base(bus, path, handlesChildPaths: false) =>
        manager = new DBusService(bus, "org.bluez").CreateAgentManager1("/org/bluez");

    // Start answers instead of the desktop's own agent until Stop.
    public static async Task<PairingAgent> Start(DBusConnection bus)
    {
        var agent = new PairingAgent(bus);
        bus.AddMethodHandler(agent);
        try
        {
            await agent.manager.RegisterAgentAsync(path, "NoInputNoOutput");
            await agent.manager.RequestDefaultAgentAsync(path);
        }
        catch (DBusErrorReplyException)
        {
            await agent.Stop();
            throw;
        }
        return agent;
    }

    // Stop gives the questions back to the desktop's own agent.
    public async Task Stop()
    {
        try
        {
            await manager.UnregisterAgentAsync(path);
        }
        catch (DBusErrorReplyException)
        {
            // It wasn't registered, or BlueZ restarted.
        }
        Connection.RemoveMethodHandler(path);
    }

    public ValueTask RequestConfirmationAsync(ObjectPath device, uint passkey) => default;

    public ValueTask RequestAuthorizationAsync(ObjectPath device) => default;

    public ValueTask AuthorizeServiceAsync(ObjectPath device, string uuid) => default;

    public ValueTask ReleaseAsync() => default;

    public ValueTask CancelAsync() => default;
}
