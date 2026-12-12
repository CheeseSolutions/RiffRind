using System.Buffers.Binary;
using System.Runtime.InteropServices;
using RiffRind.Analysis.Recording;
using RiffRind.Audio.Engine;
using RiffRind.Formats.Wav;

namespace RiffRind.Analysis.Tests;

public sealed class RecordingTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("riffrind-rec").FullName;

    /// <summary>Parses a float WAV: (channels, rate, frames from the data chunk, interleaved samples).</summary>
    private static (int Channels, int Rate, float[] Samples) ReadWav(string path)
    {
        var b = File.ReadAllBytes(path);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal(b.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4)));
        int channels = 0, rate = 0;
        float[] samples = [];
        for (var at = 12; at + 8 <= b.Length;)
        {
            var id = System.Text.Encoding.ASCII.GetString(b, at, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at + 4));
            if (id == "fmt ")
            {
                Assert.Equal(3, BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at + 8)));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at + 10));
                rate = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at + 12));
            }
            if (id == "data") samples = MemoryMarshal.Cast<byte, float>(b.AsSpan(at + 8, size)).ToArray();
            at += 8 + size + (size & 1);
        }
        return (channels, rate, samples);
    }

    [Fact]
    public void Plan_names_tracks_and_maps_tap_channels()
    {
        var both = TakePlan.Create(RecordMode.Both, 2, 48000);
        Assert.Equal(4, both.TapChannels);
        var tap = both.Tap;
        Assert.Equal(4, tap.ChannelCount);
        Assert.Equal([TapSource.Input(0), TapSource.Input(1), TapSource.ChainOutput, TapSource.ChainOutputRight],
            new[] { tap.Sources[0], tap.Sources[1], tap.Sources[2], tap.Sources[3] });
        Assert.Equal(["DI 1", "DI 2", "Processed"], both.Tracks.Select(f => f.Name));
        Assert.Equal([2, 3], both.Tracks[2].TapChannels);
        Assert.Equal(48000 * TakePlan.BufferSeconds, both.Tap.CapacityFrames);
        Assert.Equal(["DI"], TakePlan.Create(RecordMode.DI, 1, 48000).Tracks.Select(f => f.Name));
        Assert.Single(TakePlan.Create(RecordMode.Processed, 3, 48000).Tracks);
        using var sink = WavWriter.InFolder(Path.Combine(_dir, "new"), "2026-11-16 14-03-22 ", 48000)("DI", 1);
        Assert.Equal(Path.Combine(_dir, "new", "2026-11-16 14-03-22 DI.wav"), sink.Name);
    }

    [Fact]
    public void Tracks_line_up_to_the_sample()
    {
        // A fake audio thread: 3-channel frames (DI, L, R) carrying the frame number, written in 128-frame blocks.
        var plan = TakePlan.Create(RecordMode.Both, 1, 48000);
        var ring = NativeFloatRing.Allocate(plan.Tap.CapacityFrames * plan.TapChannels);
        try
        {
            using var recorder = new TakeRecorder(ring, plan, WavWriter.InFolder(_dir, "", 48000), 48000);
            const int blocks = 3000, block = 128;   // 8 s of audio, written faster than real time
            var frame = new float[block * 3];
            for (var b = 0; b < blocks; b++)
            {
                for (var t = 0; t < block; t++)
                {
                    float n = b * block + t;
                    frame[t * 3] = n; frame[t * 3 + 1] = -n; frame[t * 3 + 2] = n + 0.5f;
                }
                while (!ring.TryWriteAll(frame)) Thread.Sleep(1); // test only: wait instead of dropping
            }
            var result = recorder.Stop();
            Assert.Null(result.Error);
            Assert.Equal(0, result.DroppedFrames);
            Assert.Equal(blocks * block, result.Frames);

            var (dc, dr, di) = ReadWav(result.Files[0]);
            var (pc, pr, wet) = ReadWav(result.Files[1]);
            Assert.Equal((1, 48000), (dc, dr));
            Assert.Equal((2, 48000), (pc, pr));
            Assert.Equal(blocks * block, di.Length);
            Assert.Equal(blocks * block * 2, wet.Length);
            for (var n = 0; n < di.Length; n++)
            {
                Assert.Equal(n, di[n]);
                Assert.Equal(-n, wet[2 * n]);
                Assert.Equal(n + 0.5f, wet[2 * n + 1]);
            }
        }
        finally { ring.Free(); }
    }

    [Fact]
    public void Header_is_valid_while_recording_and_drops_are_counted()
    {
        var plan = TakePlan.Create(RecordMode.DI, 1, 48000);
        var ring = NativeFloatRing.Allocate(1024);
        try
        {
            using var recorder = new TakeRecorder(ring, plan, WavWriter.InFolder(_dir, "", 48000), 48000);
            var block = new float[ring.Capacity * 4];
            Assert.False(ring.TryWriteAll(block)); // more than the ring holds: dropped whole
            Assert.Equal(block.Length, recorder.DroppedFrames);
            var ok = new float[256];
            for (var i = 0; i < 40; i++) { while (!ring.TryWriteAll(ok)) Thread.Sleep(1); Thread.Sleep(30); } // ≈ 1.2 s
            Thread.Sleep(300);
            using (var f = new FileStream(Path.Combine(_dir, "DI.wav"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var header = new byte[58];
                f.ReadExactly(header);
                var data = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(54));
                Assert.True(data > 0 && data % 4 == 0 && data <= f.Length - 58, $"data {data}, file {f.Length}");
            }
            var result = recorder.Stop();
            Assert.Equal(40 * 256, result.Frames);
            Assert.Equal(block.Length, result.DroppedFrames);
        }
        finally { ring.Free(); }
    }

    [Fact]
    public void A_stopped_recorder_no_longer_reads_the_tap()
    {
        // The app destroys the tap right after Stop and may still ask for the counters in the same UI frame.
        var plan = TakePlan.Create(RecordMode.DI, 1, 48000);
        var ring = NativeFloatRing.Allocate(1024);
        var recorder = new TakeRecorder(ring, plan, WavWriter.InFolder(_dir, "", 48000), 48000);
        var tooMuch = ring.Capacity + 1;
        Assert.False(ring.TryWriteAll(new float[tooMuch]));
        var result = recorder.Stop();
        ring.Free();
        Assert.Equal(tooMuch, result.DroppedFrames);
        Assert.Equal(result.DroppedFrames, recorder.DroppedFrames); // from the result, not the freed ring
        Assert.Equal(0, recorder.Frames);
        Assert.Same(result, recorder.Stop());
        recorder.Dispose();
    }

    [Fact]
    public void Unwritable_folder_fails_at_start()
    {
        var file = Path.Combine(_dir, "not-a-folder");
        File.WriteAllText(file, "");
        var plan = TakePlan.Create(RecordMode.DI, 1, 48000);
        var ring = NativeFloatRing.Allocate(1024);
        try { Assert.ThrowsAny<IOException>(() => new TakeRecorder(ring, plan, WavWriter.InFolder(Path.Combine(file, "sub"), "", 48000), 48000)); }
        finally { ring.Free(); }
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
