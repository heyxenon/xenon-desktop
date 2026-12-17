using System.Text.Json;
using System.Text.Json.Serialization;

namespace Xenon;

// No screen_on: Windows only reports display changes to a registered
// listener, and Linux desktops share no call for it. in_front is null while
// the screen is locked. On Linux it comes from AT-SPI, so it is also null
// when the app in front doesn't show itself there, as some apps do only while
// the desktop's accessibility is on. Battery and charging are null without a
// battery.
static partial class DeviceState
{
    sealed record State(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InFront,
        bool Locked,
        int? Battery,
        bool? Charging);

}
