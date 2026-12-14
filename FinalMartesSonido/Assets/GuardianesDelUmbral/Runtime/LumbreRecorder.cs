using System;
using System.Runtime.InteropServices;

namespace GuardianesDelUmbral
{
    // Used on Unity's main thread. WinMM owns queued headers until it returns them.
    // No managed callbacks, file I/O, Unity audio or changes to the system mixer.
    internal sealed class LumbreRecorder : IDisposable
    {
        internal const int Rate = 48000;
        const int Block = Rate / 40; // 25 ms
        internal const float MaxSeconds = 1.5f;
        const int Limit = (int)(MaxSeconds * Rate);
        const uint Mapper = uint.MaxValue;
        const uint Done = 1;
        const string WinMM = "winmm.dll";

        Wave stream;
        short[] pcm;
        int readBlocks, captured;
        bool disposed;

        internal bool Recording => stream != null && stream.Input;
        internal bool Playing => stream != null && !stream.Input;
        internal float Level { get; private set; }
        internal float Seconds => (float)captured / Rate;

        internal static string[] Devices()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return new[] { "Predeterminado" };
            var names = new string[checked((int)waveInGetNumDevs() + 1)];
            names[0] = "Predeterminado";
            for (int i = 1; i < names.Length; i++)
            {
                uint result = waveInGetDevCapsW(new UIntPtr((uint)(i - 1)), out var caps,
                    (uint)Marshal.SizeOf<InputCaps>());
                names[i] = result == 0 && !string.IsNullOrWhiteSpace(caps.name)
                    ? caps.name.Trim() : "Micrófono " + i;
            }
            return names;
        }

        internal void Record(int deviceIndex)
        {
            Begin();
            if (deviceIndex < 0 || (uint)deviceIndex > waveInGetNumDevs())
                throw new InvalidOperationException("El micrófono seleccionado ya no está disponible.");
            var buffer = new short[Limit];
            stream = Wave.Open(deviceIndex == 0 ? Mapper : (uint)(deviceIndex - 1), null);
            pcm = buffer;
        }

        internal void Preview(float[] samples)
        {
            Begin();
            if (samples == null || samples.Length == 0)
                throw new InvalidOperationException("No hay audio para escuchar.");
            var output = new short[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                float x = samples[i];
                output[i] = float.IsNaN(x) ? (short)0 :
                    (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(x * 32768.0)));
            }
            stream = Wave.Open(Mapper, output);
        }

        void Begin()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LumbreRecorder));
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                throw new PlatformNotSupportedException("El grabador requiere Windows.");
            Stop();
        }

        internal void Tick()
        {
            if (Recording) ReadCompleted();
            else if (Playing && stream.Completed(0)) Stop();
        }

        void ReadCompleted()
        {
            int start = captured;
            while (readBlocks < Limit / Block && stream.Completed(readBlocks))
            {
                captured += stream.CopyBlock(readBlocks++, pcm, captured);
            }
            // Keep the last reading until another driver block arrives.
            if (captured == start) return;
            int peak = 0;
            for (int i = start; i < captured; i++)
                peak = Math.Max(peak, Math.Abs((int)pcm[i]));
            Level = peak / 32768f;
        }

        internal float[] Finish()
        {
            if (!Recording) return Array.Empty<float>();
            try
            {
                // Stop returns the current partial buffer. Reset releases the empty ones.
                stream.FinishInput();
                ReadCompleted();
                var samples = new float[captured];
                for (int i = 0; i < samples.Length; i++) samples[i] = pcm[i] / 32768f;
                return samples;
            }
            finally
            {
                stream.Dispose();
                stream = null;
                pcm = null;
                Level = 0;
            }
        }

        internal void Stop()
        {
            stream?.Dispose();
            stream = null;
            pcm = null;
            readBlocks = captured = 0;
            Level = 0;
        }

        public void Dispose()
        {
            Stop();
            disposed = true;
        }

        // A single unmanaged allocation holds every WAVEHDR followed by its PCM storage.
        // Queue the entire take up front, so a slow frame never drops a block.
        sealed class Wave : IDisposable
        {
            static readonly int HeaderSize = Marshal.SizeOf<Header>();
            static readonly int FlagsOffset = Marshal.OffsetOf<Header>(nameof(Header.flags)).ToInt32();
            static readonly int BytesOffset = Marshal.OffsetOf<Header>(nameof(Header.bytesRecorded)).ToInt32();
            readonly int blocks;
            internal readonly bool Input;
            IntPtr handle, device;
            int prepared;
            bool reset;

            Wave(bool input, int samples)
            {
                Input = input;
                blocks = input ? Limit / Block : 1;
                handle = Marshal.AllocHGlobal(checked(blocks * HeaderSize + samples * sizeof(short)));
            }

            IntPtr HeaderAt(int i) => IntPtr.Add(handle, i * HeaderSize);
            IntPtr DataAt(int i) => IntPtr.Add(handle, blocks * HeaderSize + i * Block * sizeof(short));

            internal static Wave Open(uint index, short[] output)
            {
                var wave = new Wave(output == null, output?.Length ?? Limit);
                try
                {
                    wave.Queue(index, output);
                    return wave;
                }
                catch
                {
                    wave.Dispose();
                    throw;
                }
            }

            void Queue(uint index, short[] output)
            {
                var format = new Format
                {
                    tag = 1, channels = 1, rate = Rate, bytesPerSecond = Rate * 2,
                    blockAlign = 2, bits = 16
                };
                // CALLBACK_NULL. WAVE_MAPPER is used for the default input and output.
                IntPtr opened;
                Check(Input
                    ? waveInOpen(out opened, index, ref format, IntPtr.Zero, IntPtr.Zero, 0)
                    : waveOutOpen(out opened, index, ref format, IntPtr.Zero, IntPtr.Zero, 0));
                device = opened;
                if (!Input) Marshal.Copy(output, 0, DataAt(0), output.Length);
                for (int i = 0; i < blocks; i++)
                {
                    var header = HeaderAt(i);
                    Marshal.StructureToPtr(new Header
                    {
                        data = DataAt(i),
                        length = (uint)((Input ? Block : output.Length) * sizeof(short))
                    }, header, false);
                    Check(Input ? waveInPrepareHeader(device, header, (uint)HeaderSize)
                                : waveOutPrepareHeader(device, header, (uint)HeaderSize));
                    prepared++;
                    Check(Input ? waveInAddBuffer(device, header, (uint)HeaderSize)
                                : waveOutWrite(device, header, (uint)HeaderSize));
                }
                if (Input) Check(waveInStart(device));
            }

            internal bool Completed(int i) => (Marshal.ReadInt32(HeaderAt(i), FlagsOffset) & Done) != 0;

            internal int CopyBlock(int i, short[] target, int offset)
            {
                int count = Math.Min(Block, Math.Max(0, Marshal.ReadInt32(HeaderAt(i), BytesOffset)) / 2);
                if (count != 0) Marshal.Copy(DataAt(i), target, offset, count);
                return count;
            }

            internal void FinishInput()
            {
                Check(waveInStop(device));
                Check(waveInReset(device));
                reset = true;
            }

            void Check(uint result)
            {
                if (result == 0) return;
                if (result == 32)
                    throw new InvalidOperationException("El dispositivo no admite audio mono a 48 kHz.");
                if (!Input)
                    throw new InvalidOperationException("No se pudo reproducir la grabación.");
                if (result == 4)
                    throw new InvalidOperationException("El micrófono está ocupado.");
                throw new InvalidOperationException("Revisá el micrófono y los permisos de Windows.");
            }

            public void Dispose()
            {
                // Reset is synchronous for CALLBACK_NULL. Retry a transient STILLPLAYING
                // without ever freeing memory while a driver still owns its headers.
                if (Release() || Release()) GC.SuppressFinalize(this);
            }

            ~Wave()
            {
                if (!Release()) GC.ReRegisterForFinalize(this);
            }

            bool Release()
            {
                if (handle == IntPtr.Zero) return true;
                if (device != IntPtr.Zero)
                {
                    if (!reset)
                    {
                        if (Input) waveInReset(device);
                        else waveOutReset(device);
                    }
                    reset = false;
                    while (prepared > 0)
                    {
                        var header = HeaderAt(prepared - 1);
                        uint result = Input ? waveInUnprepareHeader(device, header, (uint)HeaderSize)
                                            : waveOutUnprepareHeader(device, header, (uint)HeaderSize);
                        if (result == 33) return false;
                        prepared--;
                    }
                    uint closed = Input ? waveInClose(device) : waveOutClose(device);
                    if (closed == 33) return false;
                    device = IntPtr.Zero;
                }
                Marshal.FreeHGlobal(handle);
                handle = IntPtr.Zero;
                return true;
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format
        {
            public ushort tag, channels;
            public uint rate, bytesPerSecond;
            public ushort blockAlign, bits, extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public IntPtr data;
            public uint length, bytesRecorded;
            public UIntPtr user;
            public uint flags, loops;
            public IntPtr next;
            public UIntPtr reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InputCaps
        {
            public ushort manufacturer, product;
            public uint version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
            public uint formats;
            public ushort channels, reserved;
        }

        [DllImport(WinMM)] static extern uint waveInGetNumDevs();
        [DllImport(WinMM, ExactSpelling = true)] static extern uint waveInGetDevCapsW(UIntPtr id, out InputCaps caps, uint size);
        [DllImport(WinMM)] static extern uint waveInOpen(out IntPtr dev, uint id, ref Format format, IntPtr callback, IntPtr user, uint flags);
        [DllImport(WinMM)] static extern uint waveInPrepareHeader(IntPtr dev, IntPtr header, uint size);
        [DllImport(WinMM)] static extern uint waveInAddBuffer(IntPtr dev, IntPtr header, uint size);
        [DllImport(WinMM)] static extern uint waveInStart(IntPtr dev);
        [DllImport(WinMM)] static extern uint waveInStop(IntPtr dev);
        [DllImport(WinMM)] static extern uint waveInReset(IntPtr dev);
        [DllImport(WinMM)] static extern uint waveInUnprepareHeader(IntPtr dev, IntPtr header, uint size);
        [DllImport(WinMM)] static extern uint waveInClose(IntPtr dev);
        [DllImport(WinMM)] static extern uint waveOutOpen(out IntPtr dev, uint id, ref Format format, IntPtr callback, IntPtr user, uint flags);
        [DllImport(WinMM)] static extern uint waveOutPrepareHeader(IntPtr dev, IntPtr header, uint size);
        [DllImport(WinMM)] static extern uint waveOutWrite(IntPtr dev, IntPtr header, uint size);
        [DllImport(WinMM)] static extern uint waveOutReset(IntPtr dev);
        [DllImport(WinMM)] static extern uint waveOutUnprepareHeader(IntPtr dev, IntPtr header, uint size);
        [DllImport(WinMM)] static extern uint waveOutClose(IntPtr dev);
    }
}
