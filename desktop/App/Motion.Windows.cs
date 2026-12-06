using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xenon;

static partial class Motion
{
    private static partial bool ReadReduced()
    {
        int animates = 1;
        unsafe
        {
            PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION, 0, &animates, 0);
        }
        return animates == 0;
    }
}
