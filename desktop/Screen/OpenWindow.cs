using System.Text.Json.Serialization;

namespace Xenon;

// OpenWindow is a window a person can switch to. Inoperable says why xenon
// can't operate it, if it can't.
record OpenWindow(string Title, string App, bool Minimized,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Inoperable);
