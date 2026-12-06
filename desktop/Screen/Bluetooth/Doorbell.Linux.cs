using System.Collections.Concurrent;
using System.Text;
using Tmds.DBus.Protocol;

namespace Xenon;

// Doorbell is a small Bluetooth LE service on this computer that xenon on
// the devices nearby listens to: on an iPhone, which iOS pauses once xenon
// isn't in front, iOS wakes xenon at each ring, and it writes its answer
// back. Go signs each ring and its answer with the secret it keeps for the
// listener, so the service itself trusts no one, and unpaired devices can
// subscribe.
sealed class Doorbell(DBusConnection bus, string adapter)
{
    const string path = "/dev/xenon/doorbell", advertised = "/dev/xenon/doorbell_advertisement";
    const string service = "c7971390-1da0-4f59-9690-138e1a4facc4", bellUuid = "369e7dcb-08b1-42de-b212-8a8842bbe7bb";

    // iOS gives a woken app about 10 s.
    static readonly TimeSpan answering = TimeSpan.FromSeconds(10);

    // Each ring's waiter for the device that answers, by the answer it waits for.
    readonly ConcurrentDictionary<string, TaskCompletionSource<string>> waiting = new();
    GattApplication? application;
    GattCharacteristic? bell;
    Advertisement? advertisement;

    // Serve has BlueZ serve the doorbell and advertise it, unless it does already.
    public async Task Serve()
    {
        if (application != null)
        {
            return;
        }
        var doorbell = new GattService(bus, $"{path}/service", service);
        bell = new GattCharacteristic(bus, $"{doorbell.Path}/bell", doorbell, bellUuid, ["notify", "write"], [], Answered);
        application = await GattApplication.Register(bus, adapter, path, [doorbell, bell]);
        try
        {
            advertisement = await Advertisement.Start(bus, adapter, advertised, service, keyboard: null, discoverable: true);
        }
        catch (DBusErrorReplyException)
        {
            await Close();
            throw;
        }
    }

    // Ring tells every subscribed iPhone Go's signed ring, "<number> <signature>",
    // for device, and returns the BlueZ path of the one that writes answer back.
    public async Task<string> Ring(string ring, string answer, string device)
    {
        if (bell is not { Notifying: true })
        {
            throw Radio.Failure("bluetooth.not_listening", new { device });
        }
        var answered = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting[answer] = answered;
        try
        {
            bell.Notify(Encoding.UTF8.GetBytes(ring));
            return await answered.Task.WaitAsync(answering);
        }
        catch (TimeoutException)
        {
            throw Radio.Failure("bluetooth.no_answer", new { device });
        }
        finally
        {
            waiting.TryRemove(answer, out _);
        }
    }

    public async Task Close()
    {
        if (advertisement is { } stopping)
        {
            advertisement = null;
            await stopping.Stop();
        }
        if (application is { } served)
        {
            (application, bell) = (null, null);
            await served.Unregister();
        }
    }

    void Answered(string device, byte[] value)
    {
        if (waiting.TryGetValue(Encoding.UTF8.GetString(value), out var waiter))
        {
            waiter.TrySetResult(device);
        }
    }
}
