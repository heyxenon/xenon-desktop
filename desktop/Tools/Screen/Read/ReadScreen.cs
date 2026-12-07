using System.Text.Json;

namespace Xenon;

// screen lists the window in front and its elements, with a picture of the
// same area that tap_at, drag and zoom take their places across. The picture
// alone still shows the app when its elements can't be read, and tap_at acts
// on it.
sealed class ReadScreen(Elements elements)
{
    public async Task<object> Run(JsonElement args) => await elements.Look(did: null, read: elements.Read);
}
