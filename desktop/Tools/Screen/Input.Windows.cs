namespace Xenon;

static partial class Input
{
    private static partial IInputBackend MakeBackend() => new SharpHookInput();
}
