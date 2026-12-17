using System.Text.Json;

namespace Xenon;

// Account is a sign-in with a subscription, as Go's "account" calls answer
// it; Problem is a word, said through GoJson.Say.
sealed record Account(string Provider, string Name, string? Email, JsonElement? Problem);
