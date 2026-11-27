using System.ComponentModel;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xenon;

static partial class Video
{
    // ScreenGrab copies the primary screen, scaled to fit, into pixels of its own.
    sealed unsafe class ScreenGrab : IDisposable
    {
        readonly int screenWidth = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSCREEN);
        readonly int screenHeight = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYSCREEN);
        readonly HDC screen;
        readonly HDC memory;
        readonly HBITMAP bitmap;
        readonly HGDIOBJ previous;

        public int Width { get; }
        public int Height { get; }

        // Pixels are BGRA, top row first, as the encoder reads them.
        public byte* Pixels { get; }

        public ScreenGrab(int? size)
        {
            (Width, Height) = Fit(screenWidth, screenHeight, size);
            try
            {
                screen = PInvoke.GetDC(HWND.Null);
                memory = PInvoke.CreateCompatibleDC(screen);
                void* bits;
                var info = Bgra(Width, Height);
                bitmap = PInvoke.CreateDIBSection(memory, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, default, 0);
                if (bitmap.IsNull)
                {
                    throw new Win32Exception();
                }
                Pixels = (byte*)bits;
                previous = PInvoke.SelectObject(memory, (HGDIOBJ)bitmap.Value);
                // Halftone averages the pixels it drops, so shrunk text stays readable.
                PInvoke.SetStretchBltMode(memory, STRETCH_BLT_MODE.HALFTONE);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Bgra describes 32-bit pixels, top row first (a negative height).
        static BITMAPINFO Bgra(int width, int height) => new()
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
            },
        };

        public void Capture()
        {
            // The secure desktop, as UAC and the lock screen show, can't be
            // copied, so the last picture stands until it goes.
            if (Width == screenWidth && Height == screenHeight)
            {
                PInvoke.BitBlt(memory, 0, 0, Width, Height, screen, 0, 0, ROP_CODE.SRCCOPY);
            }
            else
            {
                PInvoke.StretchBlt(memory, 0, 0, Width, Height, screen, 0, 0, screenWidth, screenHeight, ROP_CODE.SRCCOPY);
            }
            // GDI may batch drawing; the pixels are only there once it's flushed.
            PInvoke.GdiFlush();
        }

        public void Dispose()
        {
            if (!previous.IsNull)
            {
                PInvoke.SelectObject(memory, previous);
            }
            if (!bitmap.IsNull)
            {
                PInvoke.DeleteObject((HGDIOBJ)bitmap.Value);
            }
            if (!memory.IsNull)
            {
                PInvoke.DeleteDC(memory);
            }
            if (!screen.IsNull)
            {
                PInvoke.ReleaseDC(HWND.Null, screen);
            }
        }
    }
}
