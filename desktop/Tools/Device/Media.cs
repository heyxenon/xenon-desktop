namespace Xenon;

// Media plays, pauses or skips what is playing, in whichever app plays it;
// each OS's half finds that app its own way.
static partial class Media
{
    const string silent = "No app on this computer plays media now.";

    static string Unknown(string? doing) => $"do is {doing}, but it takes play, pause, next or previous.";
}
