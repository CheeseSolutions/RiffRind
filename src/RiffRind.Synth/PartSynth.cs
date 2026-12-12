using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Synth.Guitar;

namespace RiffRind.Synth;

/// <summary>
/// A part's notes played by a synthesized instrument, as the dry signal the real one would bring in, so a tone can be
/// heard on the part without the song and without playing (the song tones' Listen, a lesson's Watch, through an
/// engine feed). Each kind of part has its voice: a guitar part is a plucked electric guitar
/// (<see cref="GuitarSynth"/>). Offline: renders a stretch at once, not for the audio thread.
/// </summary>
public static class PartSynth
{
    /// <summary>Peak level of the result: a real DI take's level (its notes sit about 23 dB under full scale, rms).</summary>
    public const float Peak = 0.53f;

    /// <summary>
    /// The notes of <paramref name="part"/> that start in [<paramref name="from"/>, <paramref name="to"/>), mono at
    /// <paramref name="sampleRate"/>, from <paramref name="from"/> on (sample 0 is that time), plus their ring-out.
    /// A part of an instrument without a voice yet is silent for the stretch.
    /// </summary>
    /// <param name="on">The kind of instrument that plays it (null: the part's own). A part played on keys sounds
    /// as the keys do when its player plays it by hand, whatever it was written for.</param>
    public static float[] Render(Part part, double from, double to, int sampleRate, int seed = 1, Music.InstrumentKind? on = null) => part switch
    {
        not Songs.Keyboard.KeyboardPart when on == Music.InstrumentKind.Keyboard => Keyboard.KeyboardSynth.Render(part.PitchNotes(), from, to, sampleRate),
        GuitarPart guitar => GuitarSynth.Render(guitar, from, to, sampleRate, seed),
        Songs.Keyboard.KeyboardPart keyboard => Keyboard.KeyboardSynth.Render(keyboard, from, to, sampleRate),
        _ => new float[Math.Max(0, (int)Math.Ceiling((to - from) * sampleRate))],
    };
}
