using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.MediaFoundation;

namespace Xenon;

static partial class Video
{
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
}
