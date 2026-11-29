using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Media.MediaFoundation;

namespace Xenon;

static partial class Video
{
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
}
