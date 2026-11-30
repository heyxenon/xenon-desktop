namespace Xenon;

// Notices shows each notice in xenon's own window: Windows lets only packaged
// apps post notifications with buttons.
static class Notices
{
    public static void Show(Node node, Notice notice) => NoticeWindows.Show(node, notice);
}
