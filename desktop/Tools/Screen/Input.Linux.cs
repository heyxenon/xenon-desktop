namespace Xenon;

static partial class Input
{
    private static partial IInputBackend MakeBackend() => Portal.OnWayland ? new PortalInput() : new SharpHookInput();
}
