using System;
using System.Runtime.InteropServices;
using System.Threading;

// Haptics for a DualSense on a USB cable. Its two actuators are not rumble motors but small speakers: over USB the pad
// shows up in Windows as a 4-channel sound device, channels 1-2 being its speaker and 3-4 the left and right actuator.
// So the haptic waveform is simply played to that device. Unity only plays to the default sound device, hence winmm here.
// Over Bluetooth there is no such sound device, and no haptics.
public sealed class DualSenseAudio : IDisposable
{
    public const int Rate = 48000;
    // 10 ms blocks, six of them waiting in the device at any time: with less than about 50 ms queued winmm runs dry and stutters
    // ponytail: that queue is the delay between a press and its haptic; talk to the device through WASAPI if it feels late
    const int Block = 480, Queued = 6;
    const int Channels = 4, HeaderSize = 48, FlagsAt = 24, InQueue = 0x10;

    readonly Action<float[], int> mix;
    readonly IntPtr device;
    readonly IntPtr[] headers = new IntPtr[Queued];
    readonly AutoResetEvent played; // set by the device whenever it has finished a block
    readonly Thread thread;
    volatile bool running = true;

    public bool Alive => thread.IsAlive; // false once the pad is unplugged

    // mix fills its buffer with the next samples of the waveform, -1..1; it is called from this object's own thread.
    // Returns null when no DualSense sound device is there (pad on Bluetooth, or not plugged in).
    public static DualSenseAudio Open(Action<float[], int> mix)
    {
        for (uint id = 0, n = waveOutGetNumDevs(); id < n; id++)
        {
            if (waveOutGetDevCapsW((UIntPtr)id, out var caps, (uint)Marshal.SizeOf<Caps>()) != 0) continue;
            // "Speakers (DualSense Wireless Controller)", cut to 31 characters; older drivers call it just "Wireless Controller"
            // ponytail: a DualShock 4 on USB has a (stereo) sound device of that older name too; tell them apart by USB id if both get plugged in
            if (!caps.name.Contains("DualSense") && !caps.name.Contains("Wireless Controll")) continue;
            var format = new Format
            {
                tag = 0xFFFE, channels = Channels, rate = Rate, bytesPerSecond = Rate * Channels * 2, blockAlign = Channels * 2, bits = 16,
                extraSize = 22, validBits = 16, channelMask = 0, // no speaker positions, like the device itself: channels go through one to one
                subFormat = new Guid("00000001-0000-0010-8000-00aa00389b71"), // PCM
            };
            var played = new AutoResetEvent(false);
            if (waveOutOpen(out var device, id, ref format, played.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000) != 0) continue; // CALLBACK_EVENT
            return new DualSenseAudio(device, played, mix);
        }
        return null;
    }

    DualSenseAudio(IntPtr device, AutoResetEvent played, Action<float[], int> mix)
    {
        this.device = device;
        this.played = played;
        this.mix = mix;
        for (int i = 0; i < Queued; i++)
        {
            // header and samples in one block of memory that stays put while the device holds it
            headers[i] = Marshal.AllocHGlobal(HeaderSize + Block * Channels * 2);
            for (int o = 0; o < HeaderSize; o += 4) Marshal.WriteInt32(headers[i], o, 0);
            Marshal.WriteIntPtr(headers[i], 0, headers[i] + HeaderSize);
            Marshal.WriteInt32(headers[i], IntPtr.Size, Block * Channels * 2);
            waveOutPrepareHeader(device, headers[i], HeaderSize);
        }
        thread = new Thread(Pump) { IsBackground = true, Name = "DualSense haptics" };
        thread.Start();
    }

    void Pump()
    {
        var samples = new float[Block];
        var pcm = new short[Block * Channels];
        while (running)
        {
            foreach (var header in headers)
            {
                if ((Marshal.ReadInt32(header, FlagsAt) & InQueue) != 0) continue;
                mix(samples, Block);
                for (int i = 0; i < Block; i++)
                    pcm[i * Channels + 2] = pcm[i * Channels + 3] = (short)(Math.Max(-1, Math.Min(1, samples[i])) * 32767);
                Marshal.Copy(pcm, 0, header + HeaderSize, pcm.Length);
                if (waveOutWrite(device, header, HeaderSize) != 0) running = false; // device gone
            }
            played.WaitOne(20);
        }
        waveOutReset(device);
        foreach (var header in headers)
        {
            waveOutUnprepareHeader(device, header, HeaderSize);
            Marshal.FreeHGlobal(header);
        }
        waveOutClose(device);
    }

    public void Dispose()
    {
        running = false;
        played.Set();
        thread.Join(500);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Caps
    {
        public ushort manufacturer, product;
        public uint version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
        public uint formats;
        public ushort channels, reserved;
        public uint support;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Format // WAVEFORMATEXTENSIBLE
    {
        public ushort tag, channels;
        public uint rate, bytesPerSecond;
        public ushort blockAlign, bits, extraSize, validBits;
        public uint channelMask;
        public Guid subFormat;
    }

    [DllImport("winmm.dll")] static extern uint waveOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern uint waveOutGetDevCapsW(UIntPtr id, out Caps caps, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr device, uint id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr device);
    [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr device);
}
