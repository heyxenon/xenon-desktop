namespace Xenon;

sealed partial class Node
{
    // Downloads is the desktop's download folder, as user-dirs.dirs names it, else ~/Downloads.
    static string Downloads()
    {
        GLib.Module.Initialize();
        return GLib.Functions.GetUserSpecialDir(GLib.UserDirectory.DirectoryDownload)
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
}
