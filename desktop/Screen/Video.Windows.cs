using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Media.MediaFoundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xenon;

// On Windows, GDI copies the screen and Media Foundation's own H.264 encoder
// and decoder do the video, with the colour conversion done here.
static partial class Video
{
    public static partial Task<IEncoder> Encode(EncoderSettings settings, Action<byte[], long> frame) =>
        ScreenEncoder.Start(settings, frame);

    public static partial IDecoder Decode(Action<Decoded> picture) => new H264Decoder(picture);

    const int framesPerSecond = 30;

    // ScreenEncoder copies the screen and encodes it on a thread of its own.
    sealed class ScreenEncoder : IEncoder
    {
        static readonly TimeSpan frameTime = TimeSpan.FromSeconds(1.0 / framesPerSecond);
        static readonly TimeSpan keyFrameEvery = TimeSpan.FromSeconds(2);
        static readonly Guid rateControlMode = typeof(CODECAPI_AVEncCommonRateControlMode).GUID;
        static readonly Guid meanBitRate = typeof(CODECAPI_AVEncCommonMeanBitRate).GUID;
        static readonly Guid lowLatency = typeof(CODECAPI_AVLowLatencyMode).GUID;
        static readonly Guid forceKeyFrame = typeof(CODECAPI_AVEncVideoForceKeyFrame).GUID;

        readonly EncoderSettings settings;
        readonly Action<byte[], long> frame;
        readonly TaskCompletionSource<IEncoder> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly Thread thread;
        volatile bool disposed;
        // Other threads leave these for the encoding thread, which owns the encoder.
        int askedBitrate;
        int askedKeyFrame;
        TimeSpan lastKeyFrame;
        byte[] sequenceHeader = [];

        ScreenEncoder(EncoderSettings settings, Action<byte[], long> frame)
        {
            this.settings = settings;
            this.frame = frame;
            thread = new Thread(Run) { IsBackground = true, Name = "xenon screen encoder" };
        }

        public static Task<IEncoder> Start(EncoderSettings settings, Action<byte[], long> frame)
        {
            var encoder = new ScreenEncoder(settings, frame);
            encoder.thread.Start();
            return encoder.started.Task;
        }

        public void Retune(int bitrate) => Volatile.Write(ref askedBitrate, bitrate);

        public void KeyFrame() => Volatile.Write(ref askedKeyFrame, 1);

        public void Dispose()
        {
            disposed = true;
            if (Thread.CurrentThread != thread)
            {
                thread.Join();
            }
        }

        void Run()
        {
            try
            {
                using var screen = new ScreenGrab(settings.Size);
                var encoder = NewEncoder(screen.Width, screen.Height, settings.Bitrate);
                try
                {
                    started.SetResult(this);
                    EncodeUntilDisposed(screen, encoder);
                }
                finally
                {
                    Mft.Release(encoder);
                }
            }
            catch (Exception e)
            {
                if (!started.TrySetException(e))
                {
                    Console.Error.WriteLine($"screen encoder stopped: {e}");
                }
            }
        }

        static IMFTransform NewEncoder(int width, int height, int bitrate)
        {
            var encoder = Mft.Create(PInvoke.CLSID_MSH264EncoderMFT);
            try
            {
                var codec = (ICodecAPI)encoder;
                // Rate control is fixed once the output type is set, so it goes first.
                codec.SetValue(rateControlMode, (uint)eAVEncCommonRateControlMode.eAVEncCommonRateControlMode_CBR);
                codec.SetValue(lowLatency, true);
                var output = Mft.VideoType(PInvoke.MFVideoFormat_H264, width, height);
                output.SetUINT32(PInvoke.MF_MT_AVG_BITRATE, (uint)bitrate);
                // Baseline has no B-frames, and WebRTC watchers all decode it.
                output.SetUINT32(PInvoke.MF_MT_MPEG2_PROFILE, (uint)eAVEncH264VProfile.eAVEncH264VProfile_Base);
                Mft.SetOutputType(encoder, output);
                Mft.SetInputType(encoder, Mft.VideoType(PInvoke.MFVideoFormat_NV12, width, height));
                Mft.BeginStreaming(encoder);
                return encoder;
            }
            catch
            {
                Mft.Release(encoder);
                throw;
            }
        }

        void EncodeUntilDisposed(ScreenGrab screen, IMFTransform encoder)
        {
            var codec = (ICodecAPI)encoder;
            var clock = Stopwatch.StartNew();
            var due = TimeSpan.Zero;
            while (!disposed)
            {
                WaitUntil(clock, due);
                var now = clock.Elapsed;
                // Behind schedule, the next frame goes as soon as this one is done.
                due = TimeSpan.FromTicks(Math.Max((due + frameTime).Ticks, now.Ticks));
                TakeAsks(codec, now);
                screen.Capture();
                EncodeFrame(encoder, screen, (long)now.TotalMicroseconds);
            }
        }

        static void WaitUntil(Stopwatch clock, TimeSpan due)
        {
            var wait = due - clock.Elapsed;
            if (wait > TimeSpan.Zero)
            {
                Thread.Sleep(wait);
            }
        }

        // TakeAsks applies a new bitrate, and a key frame when asked or due.
        void TakeAsks(ICodecAPI codec, TimeSpan now)
        {
            var bitrate = Interlocked.Exchange(ref askedBitrate, 0);
            if (bitrate > 0)
            {
                codec.SetValue(meanBitRate, (uint)bitrate);
            }
            if (Interlocked.Exchange(ref askedKeyFrame, 0) == 1 || now - lastKeyFrame >= keyFrameEvery)
            {
                codec.SetValue(forceKeyFrame, 1u);
                lastKeyFrame = now;
            }
        }

        void EncodeFrame(IMFTransform encoder, ScreenGrab screen, long micros)
        {
            var input = Nv12Sample(screen);
            try
            {
                input.SetSampleTime(micros * 10);
                input.SetSampleDuration(frameTime.Ticks);
                encoder.ProcessInput(0, input, 0);
            }
            finally
            {
                Mft.Release(input);
            }
            while (Mft.Output(encoder) is { } output)
            {
                try
                {
                    Send(encoder, output);
                }
                finally
                {
                    Mft.Release(output);
                }
            }
        }

        static unsafe IMFSample Nv12Sample(ScreenGrab screen)
        {
            var length = (uint)Nv12.Length(screen.Width, screen.Height);
            var buffer = Mft.NewBuffer(length);
            try
            {
                buffer.Lock(out var nv12);
                Nv12.FromBgra(screen.Pixels, screen.Width, screen.Height, nv12);
                buffer.Unlock();
            }
            catch
            {
                Mft.Release(buffer);
                throw;
            }
            return Mft.Wrap(buffer, length);
        }

        void Send(IMFTransform encoder, IMFSample output)
        {
            output.GetSampleTime(out var time);
            var bytes = Mft.Bytes(output);
            if (AnnexB.Has(bytes, AnnexB.Idr) && !AnnexB.Has(bytes, AnnexB.Sps))
            {
                bytes = [.. SequenceHeader(encoder), .. bytes];
            }
            frame(bytes, time / 10);
        }

        // SequenceHeader is the encoder's SPS and PPS, for a key frame that came without them.
        byte[] SequenceHeader(IMFTransform encoder)
        {
            if (sequenceHeader.Length == 0)
            {
                encoder.GetOutputCurrentType(0, out var type);
                try
                {
                    sequenceHeader = Mft.Blob(type, PInvoke.MF_MT_MPEG_SEQUENCE_HEADER) ?? [];
                }
                finally
                {
                    Mft.Release(type);
                }
            }
            return sequenceHeader;
        }
    }

    // H264Decoder decodes the frames pushed to it on a thread of its own.
    sealed class H264Decoder : IDecoder
    {
        readonly BlockingCollection<byte[]> frames = new();
        readonly Action<Decoded> picture;
        readonly Thread thread;
        Nv12.Layout layout;

        public H264Decoder(Action<Decoded> picture)
        {
            this.picture = picture;
            thread = new Thread(Run) { IsBackground = true, Name = "xenon screen decoder" };
            thread.Start();
        }

        public void Push(byte[] frame)
        {
            try
            {
                frames.Add(frame);
            }
            catch (InvalidOperationException)
            {
                // Disposed, or stopped by an error: the frame goes nowhere.
            }
        }

        public void Dispose()
        {
            frames.CompleteAdding();
            if (Thread.CurrentThread != thread)
            {
                thread.Join();
            }
        }

        void Run()
        {
            try
            {
                var decoder = NewDecoder();
                try
                {
                    foreach (var frame in frames.GetConsumingEnumerable())
                    {
                        DecodeFrame(decoder, frame);
                    }
                }
                finally
                {
                    Mft.Release(decoder);
                }
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"screen decoder stopped: {e}");
            }
            finally
            {
                frames.CompleteAdding();
            }
        }

        IMFTransform NewDecoder()
        {
            var decoder = Mft.Create(PInvoke.CLSID_MSH264DecoderMFT);
            try
            {
                decoder.GetAttributes(out var attributes);
                attributes.SetUINT32(PInvoke.MF_LOW_LATENCY, 1);
                Mft.Release(attributes);
                Mft.SetInputType(decoder, Mft.VideoType(PInvoke.MFVideoFormat_H264));
                layout = UseNv12Output(decoder);
                Mft.BeginStreaming(decoder);
                return decoder;
            }
            catch
            {
                Mft.Release(decoder);
                throw;
            }
        }

        // UseNv12Output picks NV12 from the types the decoder offers, which
        // change with the stream's size.
        static Nv12.Layout UseNv12Output(IMFTransform decoder)
        {
            for (uint index = 0; ; index++)
            {
                decoder.GetOutputAvailableType(0, index, out var type);
                try
                {
                    type.GetGUID(PInvoke.MF_MT_SUBTYPE, out var subtype);
                    if (subtype == PInvoke.MFVideoFormat_NV12)
                    {
                        decoder.SetOutputType(0, type, 0);
                        return Nv12.LayoutOf(type);
                    }
                }
                finally
                {
                    Mft.Release(type);
                }
            }
        }

        void DecodeFrame(IMFTransform decoder, byte[] frame)
        {
            var input = Mft.SampleOf(frame);
            try
            {
                decoder.ProcessInput(0, input, 0);
            }
            finally
            {
                Mft.Release(input);
            }
            while (NextPicture(decoder) is { } decoded)
            {
                picture(decoded);
            }
        }

        // NextPicture is the decoder's next picture, or null once it needs more input.
        Decoded? NextPicture(IMFTransform decoder)
        {
            while (true)
            {
                try
                {
                    var output = Mft.Output(decoder);
                    if (output == null)
                    {
                        return null;
                    }
                    try
                    {
                        return Nv12.ToDecoded(output, layout);
                    }
                    finally
                    {
                        Mft.Release(output);
                    }
                }
                catch (COMException e) when (e.HResult == HRESULT.MF_E_TRANSFORM_STREAM_CHANGE.Value)
                {
                    layout = UseNv12Output(decoder);
                }
            }
        }
    }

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

    // Mft holds what the encoder and decoder share of Media Foundation.
    static class Mft
    {
        // Media Foundation starts once and stays for the app's life.
        static readonly Lazy<HRESULT> started = new(() => PInvoke.MFStartup(PInvoke.MF_VERSION, PInvoke.MFSTARTUP_NOSOCKET));

        public static IMFTransform Create(Guid clsid)
        {
            started.Value.ThrowOnFailure();
            return (IMFTransform)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, throwOnError: true)!)!;
        }

        public static IMFMediaType VideoType(Guid subtype)
        {
            PInvoke.MFCreateMediaType(out var type).ThrowOnFailure();
            type.SetGUID(PInvoke.MF_MT_MAJOR_TYPE, PInvoke.MFMediaType_Video);
            type.SetGUID(PInvoke.MF_MT_SUBTYPE, subtype);
            return type;
        }

        public static IMFMediaType VideoType(Guid subtype, int width, int height)
        {
            var type = VideoType(subtype);
            type.SetUINT64(PInvoke.MF_MT_FRAME_SIZE, Pair(width, height));
            type.SetUINT64(PInvoke.MF_MT_FRAME_RATE, Pair(framesPerSecond, 1));
            type.SetUINT64(PInvoke.MF_MT_PIXEL_ASPECT_RATIO, Pair(1, 1));
            type.SetUINT32(PInvoke.MF_MT_INTERLACE_MODE, (uint)MFVideoInterlaceMode.MFVideoInterlace_Progressive);
            return type;
        }

        // Pair packs two numbers into one attribute, as MFSetAttributeSize does.
        static ulong Pair(int high, int low) => (ulong)(uint)high << 32 | (uint)low;

        public static void SetInputType(IMFTransform transform, IMFMediaType type)
        {
            try
            {
                transform.SetInputType(0, type, 0);
            }
            finally
            {
                Release(type);
            }
        }

        public static void SetOutputType(IMFTransform transform, IMFMediaType type)
        {
            try
            {
                transform.SetOutputType(0, type, 0);
            }
            finally
            {
                Release(type);
            }
        }

        public static void BeginStreaming(IMFTransform transform)
        {
            transform.ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0);
            transform.ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0);
        }

        // Output is the transform's next sample, or null once it needs more input.
        public static IMFSample? Output(IMFTransform transform)
        {
            transform.GetOutputStreamInfo(0, out var info);
            const uint itsOwnSamples = (uint)(_MFT_OUTPUT_STREAM_INFO_FLAGS.MFT_OUTPUT_STREAM_PROVIDES_SAMPLES
                | _MFT_OUTPUT_STREAM_INFO_FLAGS.MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES);
            var buffers = new MFT_OUTPUT_DATA_BUFFER[1];
            if ((info.dwFlags & itsOwnSamples) == 0)
            {
                buffers[0].pSample = Wrap(NewBuffer(info.cbSize), 0);
            }
            try
            {
                transform.ProcessOutput(0, 1, buffers, out _);
                return buffers[0].pSample;
            }
            catch (COMException e)
            {
                Release(buffers[0].pSample);
                if (e.HResult == HRESULT.MF_E_TRANSFORM_NEED_MORE_INPUT.Value)
                {
                    return null;
                }
                throw;
            }
            finally
            {
                Release(buffers[0].pEvents);
            }
        }

        public static IMFMediaBuffer NewBuffer(uint length)
        {
            PInvoke.MFCreateMemoryBuffer(length, out var buffer).ThrowOnFailure();
            return buffer;
        }

        // Wrap puts a buffer holding length bytes into a new sample, which keeps it.
        public static IMFSample Wrap(IMFMediaBuffer buffer, uint length)
        {
            try
            {
                buffer.SetCurrentLength(length);
                PInvoke.MFCreateSample(out var sample).ThrowOnFailure();
                sample.AddBuffer(buffer);
                return sample;
            }
            finally
            {
                Release(buffer);
            }
        }

        public static unsafe IMFSample SampleOf(byte[] bytes)
        {
            var buffer = NewBuffer((uint)bytes.Length);
            try
            {
                buffer.Lock(out var data);
                bytes.CopyTo(new Span<byte>(data, bytes.Length));
                buffer.Unlock();
            }
            catch
            {
                Release(buffer);
                throw;
            }
            return Wrap(buffer, (uint)bytes.Length);
        }

        public static unsafe byte[] Bytes(IMFSample sample)
        {
            sample.ConvertToContiguousBuffer(out var buffer);
            try
            {
                buffer.Lock(out var data, out _, out var length);
                try
                {
                    return new ReadOnlySpan<byte>(data, (int)length).ToArray();
                }
                finally
                {
                    buffer.Unlock();
                }
            }
            finally
            {
                Release(buffer);
            }
        }

        // Blob is an attribute's bytes, or null when it has none.
        public static byte[]? Blob(IMFAttributes attributes, in Guid key)
        {
            try
            {
                attributes.GetBlobSize(key, out var size);
                var blob = new byte[size];
                attributes.GetBlob(key, blob);
                return blob;
            }
            catch (COMException)
            {
                return null;
            }
        }

        public static uint UInt32(IMFAttributes attributes, in Guid key, uint missing)
        {
            try
            {
                attributes.GetUINT32(key, out var value);
                return value;
            }
            catch (COMException)
            {
                return missing;
            }
        }

        // Release lets go of a COM object now rather than when the collector runs.
        public static void Release(object? com)
        {
            if (com != null)
            {
                Marshal.FinalReleaseComObject(com);
            }
        }
    }

    // Nv12 converts between BGRA and NV12 with BT.601's limited range: a byte
    // of brightness per pixel, then a blue and red difference byte per 2x2 block.
    static unsafe class Nv12
    {
        // Layout is where a decoded NV12 picture lies in its buffer: the size
        // to show, and the stride and rows of its padded brightness plane.
        public readonly record struct Layout(int Width, int Height, int Stride, int Rows);

        public static int Length(int width, int height) => width * height * 3 / 2;

        public static Layout LayoutOf(IMFMediaType type)
        {
            type.GetUINT64(PInvoke.MF_MT_FRAME_SIZE, out var size);
            var (width, rows) = ((int)(size >> 32), (int)(uint)size);
            var stride = (int)Mft.UInt32(type, PInvoke.MF_MT_DEFAULT_STRIDE, (uint)width);
            // The decoder pads its frame to whole macroblocks; the aperture is what to show.
            if (Mft.Blob(type, PInvoke.MF_MT_MINIMUM_DISPLAY_APERTURE) is { Length: >= 16 } blob)
            {
                var area = MemoryMarshal.Read<MFVideoArea>(blob);
                return new(area.Area.cx, area.Area.cy, stride, rows);
            }
            return new(width, rows, stride, rows);
        }

        public static void FromBgra(byte* bgra, int width, int height, byte* nv12)
        {
            var chroma = nv12 + width * height;
            for (var y = 0; y < height; y += 2)
            {
                var top = bgra + y * width * 4;
                var bottom = top + width * 4;
                var lumaTop = nv12 + y * width;
                var lumaBottom = lumaTop + width;
                var blueRed = chroma + y / 2 * width;
                for (var x = 0; x < width; x += 2)
                {
                    int b = 0, g = 0, r = 0;
                    Luma(top + x * 4, lumaTop + x, ref b, ref g, ref r);
                    Luma(top + x * 4 + 4, lumaTop + x + 1, ref b, ref g, ref r);
                    Luma(bottom + x * 4, lumaBottom + x, ref b, ref g, ref r);
                    Luma(bottom + x * 4 + 4, lumaBottom + x + 1, ref b, ref g, ref r);
                    (b, g, r) = (b >> 2, g >> 2, r >> 2);
                    blueRed[x] = (byte)(((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128);
                    blueRed[x + 1] = (byte)(((112 * r - 94 * g - 18 * b + 128) >> 8) + 128);
                }
            }
        }

        // Luma writes one pixel's brightness and adds its colour to its block's sums.
        static void Luma(byte* pixel, byte* luma, ref int b, ref int g, ref int r)
        {
            b += pixel[0];
            g += pixel[1];
            r += pixel[2];
            *luma = (byte)(((66 * pixel[2] + 129 * pixel[1] + 25 * pixel[0] + 128) >> 8) + 16);
        }

        // ToDecoded converts a decoded sample to BGRA, or is null when the
        // buffer is shorter than its layout says.
        public static Decoded? ToDecoded(IMFSample sample, Layout layout)
        {
            sample.ConvertToContiguousBuffer(out var buffer);
            try
            {
                buffer.Lock(out var nv12, out _, out var length);
                try
                {
                    if (length < layout.Stride * (layout.Rows + (layout.Rows + 1) / 2))
                    {
                        return null;
                    }
                    var pixels = new byte[layout.Width * layout.Height * 4];
                    ToBgra(nv12, layout, pixels);
                    return new Decoded(layout.Width, layout.Height, pixels);
                }
                finally
                {
                    buffer.Unlock();
                }
            }
            finally
            {
                Mft.Release(buffer);
            }
        }

        static void ToBgra(byte* nv12, Layout layout, byte[] bgra)
        {
            var chroma = nv12 + layout.Stride * layout.Rows;
            fixed (byte* output = bgra)
            {
                for (var y = 0; y < layout.Height; y++)
                {
                    var luma = nv12 + y * layout.Stride;
                    var blueRed = chroma + y / 2 * layout.Stride;
                    var row = output + y * layout.Width * 4;
                    for (var x = 0; x < layout.Width; x++)
                    {
                        var c = 298 * (luma[x] - 16);
                        var d = blueRed[x & ~1] - 128;
                        var e = blueRed[x | 1] - 128;
                        row[x * 4] = Clamp((c + 516 * d + 128) >> 8);
                        row[x * 4 + 1] = Clamp((c - 100 * d - 208 * e + 128) >> 8);
                        row[x * 4 + 2] = Clamp((c + 409 * e + 128) >> 8);
                        row[x * 4 + 3] = 255;
                    }
                }
            }
        }

        static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);
    }

    // AnnexB looks into H.264 byte streams, where each NAL unit follows a 00 00 01 start code.
    static class AnnexB
    {
        public const int Idr = 5;
        public const int Sps = 7;

        // Has says whether the stream holds a NAL unit of the type; start codes
        // can't occur inside one, so a plain scan finds them.
        public static bool Has(byte[] stream, int type)
        {
            for (var i = 2; i + 1 < stream.Length; i++)
            {
                if (stream[i] == 1 && stream[i - 1] == 0 && stream[i - 2] == 0 && (stream[i + 1] & 0x1F) == type)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
