using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Formats.Mp3;

/// <summary>MP3 as a decoder the app can offer (<see cref="AudioDecoders"/>).</summary>
public static class Mp3Format
{
    public static AudioFormat Audio { get; } = new(["mp3"], stream => new Mp3Reader(stream));
}
