using Fretbuzz.Audio.Files;
using Fretbuzz.Formats.Aac;
using Fretbuzz.Formats.GuitarPro;
using Fretbuzz.Formats.Midi;
using Fretbuzz.Formats.Mp3;
using Fretbuzz.Formats.Rb3;
using Fretbuzz.Formats.Rocksmith;
using Fretbuzz.Formats.Vorbis;
using Fretbuzz.Formats.Wav;
using Fretbuzz.Formats.Wem;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.Formats.All;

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
