using Fretbuzz.Formats.Wav;
using Fretbuzz.Game.Playback;
using Fretbuzz.Songs;

namespace Fretbuzz.Game.Tests;

public sealed class ClicksTests
{
    [Fact]
    public void A_click_track_in_memory_reads_back_with_its_clicks_on_the_beats()
    {
        List<Beat> beats = [new(0.5, 1), new(1.0, -1), new(1.5, -1)];
        var bytes = Clicks.Wav(beats, 2.0, rate: 48000);
        using var reader = new WavReader(new MemoryStream(bytes));
        Assert.Equal((2, 48000, 96000L), (reader.Channels, reader.SampleRate, reader.Frames));
        var buffer = new float[96000 * 2];
        Assert.Equal(96000, reader.Read(buffer));
        float At(double t) => buffer[(int)(t * 48000) * 2];
        Assert.True(At(0.5) > 0.3f, "the downbeat clicks loud");
        Assert.True(At(1.0) > 0.2f);
        Assert.Equal(0f, At(0.25));
        Assert.Equal(0f, At(1.9));
    }
}
