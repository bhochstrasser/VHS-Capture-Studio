using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Studio;

// A small, non-blocking Windows playback queue. Only the preview worker calls WinMM.
// Never rescale the source PCM used for the meters.
internal sealed class WaveMonitor : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct Format
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort Align, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public IntPtr Data;
        public uint Length, Recorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveOutOpen(out IntPtr device, uint id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutWrite(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutReset(IntPtr device);
    [DllImport("winmm.dll")] private static extern uint waveOutClose(IntPtr device);

    private readonly List<IntPtr> slots = new();
    private static readonly int FlagOffset = Marshal.OffsetOf<Header>(nameof(Header.Flags)).ToInt32();
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<Header>();
    private readonly short[] scaled = new short[PreviewPlan.AudioBytes / 2];
    private IntPtr device;

    private static void Check(uint error)
    {
        if (error != 0) throw new InvalidOperationException($"Windows audio output error {error}. Check the default playback device.");
    }

    public WaveMonitor()
    {
        var format = new Format { Tag = 1, Channels = 2, Rate = 48000, BytesPerSecond = 192000, Align = 4, Bits = 16 };
        Check(waveOutOpen(out device, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0));
        try
        {
            for (int i = 0; i < 10; ++i)
            {
                IntPtr ptr = Marshal.AllocHGlobal((int)HeaderSize + PreviewPlan.AudioBytes);
                try
                {
                    var header = new Header { Data = ptr + (int)HeaderSize, Length = PreviewPlan.AudioBytes };
                    Marshal.StructureToPtr(header, ptr, false);
                    Check(waveOutPrepareHeader(device, ptr, HeaderSize));
                    slots.Add(ptr);
                }
                catch { Marshal.FreeHGlobal(ptr); throw; }
            }
        }
        catch { Dispose(); throw; }
    }

    internal int QueueDepth()
    {
        int depth = 0;
        foreach (var slot in slots)
            if ((Marshal.ReadInt32(slot, FlagOffset) & 0x10) != 0) depth++;
        return depth;
    }

    public bool Push(byte[] block, int percent)
    {
        if (block.Length != PreviewPlan.AudioBytes) throw new ArgumentException("Expected a 20 ms block.");
        foreach (var slot in slots)
        {
            if ((Marshal.ReadInt32(slot, FlagOffset) & 0x10) != 0) continue; // WHDR_INQUEUE
            var pcm = MemoryMarshal.Cast<byte, short>(block.AsSpan());
            for (int i = 0; i < scaled.Length; i++) scaled[i] = (short)(pcm[i] * percent / 100);
            Marshal.Copy(scaled, 0, slot + (int)HeaderSize, scaled.Length);
            Check(waveOutWrite(device, slot, HeaderSize));
            return true;
        }
        // Discard late speaker audio instead of blocking video or accumulating delay.
        return false;
    }

    public void Dispose()
    {
        if (device == IntPtr.Zero) return;
        waveOutReset(device);
        foreach (var slot in slots)
            if (waveOutUnprepareHeader(device, slot, HeaderSize) == 0) Marshal.FreeHGlobal(slot);
        slots.Clear();
        waveOutClose(device);
        device = IntPtr.Zero;
    }
}
