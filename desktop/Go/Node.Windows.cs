using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace Xenon;

sealed partial class Node
{
    // Downloads is the person's Downloads folder, wherever they moved it.
    static string Downloads()
    {
        var found = PInvoke.SHGetKnownFolderPath(PInvoke.FOLDERID_Downloads, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, null, out var path);
        using (path)
        {
            return found.Succeeded ? path.DangerousValue.ToString() : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }
}
