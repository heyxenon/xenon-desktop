using Avalonia;

namespace Xenon;

// Places keeps where the person left a window this run, per key; xenon's own moves aren't theirs.
sealed class Places
{
    readonly Dictionary<string, PixelPoint> left = [];
    bool placing;

    public PixelPoint? Of(string key) => left.TryGetValue(key, out var at) ? at : null;

    public void Place(Action move)
    {
        placing = true;
        move();
        placing = false;
    }

    public void Remember(string key, PixelPoint at)
    {
        if (!placing)
        {
            left[key] = at;
        }
    }
}
