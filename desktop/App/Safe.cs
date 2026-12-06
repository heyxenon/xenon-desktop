namespace Xenon;

// Safe runs what an event handler starts, so a failure is logged and told instead of crashing xenon.
static class Safe
{
    public static async void Run(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine(failure);
            Dialog.Tell(failure.Message);
        }
    }
}
