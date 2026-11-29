using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.MediaFoundation;

namespace Xenon;

static partial class Video
{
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
}
