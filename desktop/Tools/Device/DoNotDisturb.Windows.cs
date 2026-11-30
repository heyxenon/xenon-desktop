using System.Text.Json;

namespace Xenon;

// DoNotDisturb can't be set here: Windows lets no app turn Focus on or off.
static class DoNotDisturb
{
    public static Task<object> Run(JsonElement args) =>
        throw new InvalidOperationException("Windows doesn't let apps turn Do Not Disturb on or off.");
}
