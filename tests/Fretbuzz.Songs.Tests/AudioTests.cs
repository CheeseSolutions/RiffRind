using Fretbuzz.Dsp;
using Fretbuzz.Formats.Wem;
using Fretbuzz.Game.Playback;
using NVorbis;

namespace Fretbuzz.Songs.Tests;

public sealed class AudioTests
{
    private static readonly byte[] Ogg = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "sine-stereo.ogg"));

    private static (float[] Samples, long Frames) Decode(byte[] ogg)
    {
        using var reader = SongAudioDecoder.Open(new MemoryStream(ogg), "ogg");
        Assert.Equal((2, 44100), (reader.Channels, reader.SampleRate));
        return (reader.ReadAll(), reader.Frames);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Wwise_vorbis_converts_back_to_the_same_audio(bool modPackets, bool inlineCodebooks)
    {
        var (expected, frames) = Decode(Ogg);
        Assert.Equal(66150, frames); // 1.5 s at 44.1 kHz

        var wem = OggToWem.Convert(Ogg, modPackets, inlineCodebooks);
        var ogg = WemToOgg.Convert(wem.Wem, inlineCodebooks ? null : wem.Library, inlineCodebooks);
        var (actual, actualFrames) = Decode(ogg);
        Assert.Equal(frames, actualFrames);
        Assert.Equal(expected.Length, actual.Length);
        Assert.Equal(expected, actual); // the same packets decode bit for bit
    }

    [Fact]
    public void Converted_ogg_has_valid_pages_and_granules()
    {
        var wem = OggToWem.Convert(Ogg, modPackets: true, inlineCodebooks: false);
        var ogg = WemToOgg.Convert(wem.Wem, wem.Library);
        using var reader = new VorbisReader(new MemoryStream(ogg), closeOnDispose: true);
        Assert.Equal(TimeSpan.FromSeconds(1.5), reader.TotalTime);
        reader.SamplePosition = 44100; // seeking needs good granules
        var buffer = new float[200];
        Assert.Equal(200, reader.ReadSamples(buffer));
        var (expected, _) = Decode(Ogg);
        for (var i = 0; i < buffer.Length; i++) Assert.Equal(expected[44100 * 2 + i], buffer[i], 4);
    }

    [Fact]
    public void Wem_audio_reads_through_the_song_audio_api()
    {
        var wem = OggToWem.Convert(Ogg, modPackets: true, inlineCodebooks: false);
        using var reader = SongAudioDecoder.Open(new MemoryStream(WemToOgg.Convert(wem.Wem, wem.Library)), "ogg");
        Assert.Equal(66150, reader.Frames);
    }

    [Fact]
    public void Default_codebook_library_is_embedded()
    {
        var library = new CodebookLibrary(WemToOgg.DefaultCodebooks);
        Assert.True(library.Count > 500, $"{library.Count} codebooks");
        Assert.NotNull(library.Get(0));
        Assert.Null(library.Get(library.Count));
    }

    [Fact]
    public void Not_wwise_audio_is_rejected_clearly()
    {
        Assert.Contains("RIFF", Assert.Throws<InvalidDataException>(() => WemToOgg.Convert(Ogg)).Message);
    }

    [Fact]
    public void Wav_files_read_as_float()
    {
        var wav = new MemoryStream();
        var w = new BinaryWriter(wav);
        w.Write("RIFF"u8); w.Write(36 + 8); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(48000 * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(8); w.Write((short)16384); w.Write((short)-16384); w.Write((short)0); w.Write((short)32767);
        wav.Position = 0;
        using var reader = SongAudioDecoder.Open(wav, "wav");
        Assert.Equal((2, 48000, 2L), (reader.Channels, reader.SampleRate, reader.Frames));
        Assert.Equal([0.5f, -0.5f, 0f, 32767 / 32768f], reader.ReadAll());
    }
}
