using System.Text.Json.Serialization;

namespace Xenon;

// OpenWindow is a window a person can switch to. Inoperable says why xenon
// can't operate it, if it can't. Raise brings it to the front, or fails when
// the desktop won't.
record OpenWindow(string Title, string App, bool Minimized,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Inoperable,
    [property: JsonIgnore] Func<Task> Raise)
{
    // A raised window reaches the front within raiseLimit, checked every raiseStep.
    static readonly TimeSpan raiseStep = TimeSpan.FromMilliseconds(120);
    static readonly TimeSpan raiseLimit = TimeSpan.FromSeconds(1.5);

    // Raised waits until inFront says the raised window is in front.
    public static async Task Raised(Func<Task<bool>> inFront, string title)
    {
        var until = DateTime.UtcNow + raiseLimit;
        while (!await inFront())
        {
            if (DateTime.UtcNow >= until)
            {
                throw new InvalidOperationException($"The desktop wouldn't bring “{title}” to the front. Ask the person to click it, then try again.");
            }
            await Task.Delay(raiseStep);
        }
    }
}
