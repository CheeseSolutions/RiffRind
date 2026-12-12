using RiffRind.Audio.Files;
using RiffRind.Formats.Aac;
using RiffRind.Formats.GuitarPro;
using RiffRind.Formats.Midi;
using RiffRind.Formats.Mp3;
using RiffRind.Formats.Rb3;
using RiffRind.Formats.Rocksmith;
using RiffRind.Formats.Vorbis;
using RiffRind.Formats.Wav;
using RiffRind.Formats.Wem;
using RiffRind.Songs.Library;

namespace RiffRind.Formats.All;

/// <summary>What the app and the tools read.</summary>
public static class StandardFormats
{
    /// <summary>The song formats. <paramref name="keys"/>: the Rocksmith keys, asked for when a PSARC is first read.</summary>
    public static ISongFormat[] Songs(Func<(RocksmithKeys? Keys, string? Error)> keys) =>
        [new RocksmithPsarcFormat(keys), new RocksmithXmlFormat(), new GuitarProFormat(), new Rb3Format(), new MidiFormat()];

    /// <summary>The song formats, with the keys read from <paramref name="keysPath"/> when first needed.</summary>
    public static ISongFormat[] Songs(string keysPath) => Songs(() =>
    {
        var keys = RocksmithKeys.Load(keysPath, out var error);
        return (keys, error);
    });

    /// <summary>The audio decoders: songs' own audio (.wem, .ogg) and music a user adds (MP3, M4A, Ogg, WAV).</summary>
    public static AudioDecoders Audio { get; } =
        new([Mp3Format.Audio, AacFormat.Audio, VorbisFormat.Audio, WavFormat.Audio, WemFormat.Audio]);
}
