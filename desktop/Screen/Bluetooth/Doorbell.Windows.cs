using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using P = Windows.Devices.Bluetooth.GenericAttributeProfile.GattCharacteristicProperties;

namespace Xenon;

// Doorbell is a small Bluetooth LE service on this computer for an iPhone's
// xenon, which iOS pauses once it isn't in front: xenon there subscribes to
// the bell, iOS wakes it at each ring, and it writes its answer back. Go
// signs each ring and its answer with a secret of the pairing, so the
// service itself trusts no one, and unpaired iPhones can subscribe.
sealed class Doorbell
{
    static readonly Guid service = new("C7971390-1DA0-4F59-9690-138E1A4FACC4"), bellUuid = new("369E7DCB-08B1-42DE-B212-8A8842BBE7BB");

    // iOS gives a woken app about 10 s.
    static readonly TimeSpan answering = TimeSpan.FromSeconds(10);

    // Each ring's waiter for the device that answers, by the answer it waits for.
    readonly ConcurrentDictionary<string, TaskCompletionSource<string>> waiting = new();
    GattServiceProvider? provider;
    GattLocalCharacteristic? bell;

    // Serve serves the doorbell and advertises it, unless it does already.
    public async Task Serve()
    {
        if (provider == null)
        {
            var made = await GattServiceProvider.CreateAsync(service);
            Radio.Check(made.Error);
            var parameters = new GattLocalCharacteristicParameters { CharacteristicProperties = P.Notify | P.Write };
            var characteristic = await made.ServiceProvider.Service.CreateCharacteristicAsync(bellUuid, parameters);
            Radio.Check(characteristic.Error);
            characteristic.Characteristic.WriteRequested += OnWrite;
            (provider, bell) = (made.ServiceProvider, characteristic.Characteristic);
        }
        // Windows refuses to start an advertisement that is on already.
        if (provider.AdvertisementStatus is GattServiceProviderAdvertisementStatus.Created or GattServiceProviderAdvertisementStatus.Stopped or GattServiceProviderAdvertisementStatus.Aborted)
        {
            provider.StartAdvertising(new() { IsConnectable = true, IsDiscoverable = true });
        }
    }

    // Ring tells every subscribed iPhone Go's signed ring, "<number> <signature>",
    // for device, and returns the GATT session of the one that writes answer back.
    public async Task<string> Ring(string ring, string answer, string device)
    {
        if (bell is not { SubscribedClients.Count: > 0 })
        {
            throw Radio.Failure("bluetooth.not_listening", new { device });
        }
        var answered = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting[answer] = answered;
        try
        {
            await bell.NotifyValueAsync(Encoding.UTF8.GetBytes(ring).AsBuffer());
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

    public void Close() => provider?.StopAdvertising();

    async void OnWrite(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
    {
        using var deferral = args.GetDeferral();
        var request = await args.GetRequestAsync();
        if (request == null)
        {
            return; // Windows refused the device access
        }
        var value = Encoding.UTF8.GetString(request.Value.ToArray());
        if (request.Option == GattWriteOption.WriteWithResponse)
        {
            request.Respond();
        }
        if (waiting.TryGetValue(value, out var waiter))
        {
            waiter.TrySetResult(args.Session.DeviceId.Id);
        }
    }
}
