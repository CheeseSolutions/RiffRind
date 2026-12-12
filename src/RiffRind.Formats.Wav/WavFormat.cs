using RiffRind.Audio.Files;

namespace RiffRind.Formats.Wav;

/// <summary>RIFF WAVE as a decoder the app can offer (<see cref="AudioDecoders"/>).</summary>
public static class WavFormat
{
    public static AudioFormat Audio { get; } = new(["wav"], stream => new WavReader(stream));
}
