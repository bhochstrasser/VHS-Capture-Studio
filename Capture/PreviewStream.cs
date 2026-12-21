using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;

namespace Studio;

// Reader for the exact non-seekable AVI layout emitted by PreviewPlan.
// This is not a general-purpose file reader. Unknown metadata is skipped by length.
public sealed class PreviewStream
{
    private readonly int frameBytes;
    private readonly object sync = new();
    private byte[] writing, latest, displaying;
    private bool pending;
    private long frames, samples, lastVideo, lastAudio;
    private readonly AudioStatistics levels = new();
    private long firstVideo, firstAudio;
    internal long FirstVideo => Interlocked.Read(ref firstVideo);
    internal long FirstAudio => Interlocked.Read(ref firstAudio);
    public long Frames => Interlocked.Read(ref frames);
    public long Samples => Interlocked.Read(ref samples);
    public long LastVideo => Interlocked.Read(ref lastVideo);
    public long LastAudio => Interlocked.Read(ref lastAudio);

    public PreviewStream(int width, int height)
    {
        if (width is < 2 or > 1280 || height is < 2 or > 960) throw new ArgumentOutOfRangeException();
        frameBytes = checked(width * height * 4);
        writing = new byte[frameBytes];
        latest = new byte[frameBytes];
        displaying = new byte[frameBytes];
    }

    // The single UI consumer owns the returned pixels until the next TakeFrame.
    public byte[]? TakeFrame()
    {
        lock (sync)
        {
            if (!pending) return null;
            (displaying, latest) = (latest, displaying);
            pending = false;
            return displaying;
        }
    }

    public (int Left, int Right) TakePeaks() => levels.TakePeaks();
    public AudioSnapshot Statistics(bool reset = false) => levels.Snapshot(reset);

    public static double Decibels(int peak) => peak <= 0 ? -60 : Math.Clamp(20 * Math.Log10(peak / 32768.0), -60, 0);

    private void Measure(ReadOnlySpan<byte> audio)
    {
        levels.Measure(audio);
        if (Interlocked.Add(ref samples, audio.Length / 4) == audio.Length / 4)
            Interlocked.Exchange(ref firstAudio, Environment.TickCount64);
        Interlocked.Exchange(ref lastAudio, Environment.TickCount64);
    }

    public void Read(Stream source, Action<byte[]>? play, CancellationToken token)
    {
        Span<byte> header = stackalloc byte[12];
        // Closing the child can end the pipe at any byte, including during the
        // first header. A requested stop is successful even in that case.
        bool Fill(Span<byte> target)
        {
            while (!target.IsEmpty)
            {
                if (token.IsCancellationRequested) return false;
                int n = source.Read(target);
                if (n == 0)
                {
                    if (token.IsCancellationRequested) return false;
                    throw new EndOfStreamException("Incomplete preview packet.");
                }
                target = target[n..];
            }
            return true;
        }
        if (token.IsCancellationRequested || source.Read(header[..1]) == 0 || !Fill(header[1..])) return;
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("AVI "u8))
            throw new InvalidDataException("Unexpected FFmpeg preview header.");
        byte[] scratch = new byte[65536];
        byte[] block = new byte[PreviewPlan.AudioBytes];
        int filled = 0;
        bool media = false;
        while (true)
        {
            if (token.IsCancellationRequested) return;
            int read = source.Read(header[..8]);
            if (read == 0) return;
            if (!Fill(header[read..8])) return;
            var id = header[..4];
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
            if (id.SequenceEqual("LIST"u8) || id.SequenceEqual("RIFF"u8))
            {
                if (!Fill(header[8..])) return;
                if (header[8..].SequenceEqual("movi"u8)) { media = true; continue; }
                if (header[8..].SequenceEqual("rec "u8) || header[8..].SequenceEqual("AVIX"u8)) continue;
                if (size < 4) throw new InvalidDataException("Invalid preview header length.");
                size -= 4;
            }
            if (size == 0) continue;
            if (size > 16 * 1024 * 1024) throw new InvalidDataException("Invalid preview packet size.");
            if (media && (id.SequenceEqual("00dc"u8) || id.SequenceEqual("00db"u8)))
            {
                if (size != frameBytes) throw new InvalidDataException("Preview frame dimensions changed.");
                if (!Fill(writing)) return;
                lock (sync)
                {
                    (writing, latest) = (latest, writing);
                    pending = true;
                }
                if (Interlocked.Increment(ref frames) == 1)
                    Interlocked.Exchange(ref firstVideo, Environment.TickCount64);
                Interlocked.Exchange(ref lastVideo, Environment.TickCount64);
            }
            else if (media && id.SequenceEqual("01wb"u8))
            {
                if (size % 4 != 0) throw new InvalidDataException("Incomplete stereo sample.");
                for (int left = (int)size; left > 0;)
                {
                    int count = Math.Min(block.Length - filled, left);
                    if (!Fill(block.AsSpan(filled, count))) return;
                    Measure(block.AsSpan(filled, count));
                    filled += count;
                    left -= count;
                    if (filled == block.Length) { play?.Invoke(block); filled = 0; }
                }
            }
            else
            {
                for (int remaining = (int)size; remaining > 0;)
                {
                    int n = Math.Min(remaining, scratch.Length);
                    if (!Fill(scratch.AsSpan(0, n))) return;
                    remaining -= n;
                }
            }
            if ((size & 1) != 0 && !Fill(scratch.AsSpan(0, 1))) return;
        }
    }
}
