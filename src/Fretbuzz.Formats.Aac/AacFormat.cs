using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Formats.Aac;

/// <summary>AAC in an MP4 container as a decoder the app can offer (<see cref="AudioDecoders"/>).</summary>
public static class AacFormat
{
    public static AudioFormat Audio { get; } = new(["m4a", "mp4"], stream => new M4aReader(stream));
}
