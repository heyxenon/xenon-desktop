namespace Xenon;

// PermissionPrompt keeps xenon's hands off a prompt that asks the person for
// a permission, such as an administrator password or the desktop's "allow
// remote control" dialog: answering it for them would give xenon, or whoever
// drives it, more than they gave. Reading such a prompt is still allowed.
static class PermissionPrompt
{
    // RefuseIfInFront fails while a permission prompt is in front. Every tool
    // that acts on the screen, and every do step, passes through it first.
    public static async Task RefuseIfInFront()
    {
        if (await Desktop.PermissionPromptInFront())
        {
            throw new UnauthorizedAccessException("That's a permission prompt; the person has to answer it themselves.");
        }
    }
}
