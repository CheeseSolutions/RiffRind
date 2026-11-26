using Fretbuzz.Songs;

namespace Fretbuzz.Game.Playback;

/// <summary>
/// A part's notes played by a synthesized guitar, as a dry pickup signal (what a cable would bring in): one
/// Karplus-Strong string per note, its pitch following bends, slides and vibrato. A new note on a string stops the one
/// ringing there, as a finger would; hammer-ons, pull-offs and taps sound without a fresh pick, muted notes are a short
/// thud, palm mutes die quickly. Played into an input (an engine feed) it lets a tone be heard on the part without the
/// song and without playing (the song tones' Listen). Offline: renders a stretch at once, not for the audio thread.
/// </summary>
public static class PartSynth
{
    /// <summary>Peak level of the result: about what a guitar's pickup brings in.</summary>
    public const float Peak = 0.4f;
    /// <summary>How long a note without a sustain rings at most (it stops earlier at the next note on its string).</summary>
    private const double Ring = 2.5;
    /// <summary>The fade a stopped string gets, so it doesn't click.</summary>
    private const double Damp = 0.012;
    private const double LowestHz = 25;

    /// <summary>
    /// The notes of <paramref name="track"/> that start in [<paramref name="from"/>, <paramref name="to"/>), mono at
    /// <paramref name="sampleRate"/>, from <paramref name="from"/> on (sample 0 is that time), plus their ring-out.
    /// </summary>
    public static float[] Render(Track track, double from, double to, int sampleRate, int seed = 1)
    {
        var notes = track.Notes.Where(n => n.Time >= from && n.Time < to && n.String < track.Tuning.Length).OrderBy(n => n.Time).ThenBy(n => n.String).ToArray();
        var length = (int)Math.Ceiling((to - from + 1.0) * sampleRate);
        var output = new float[Math.Max(1, length)];
        if (notes.Length == 0) return output;
        var random = new Random(seed);
        var delay = new float[(int)(sampleRate / LowestHz) + 4];
        for (var i = 0; i < notes.Length; i++)
        {
            var note = notes[i];
            // The string stops at the next note on it (or after its sustain, a moment after it for a short note).
            var stop = note.Time + Math.Max(note.Sustain + 0.05, note.Sustain > 0 ? 0 : Ring);
            for (var j = i + 1; j < notes.Length; j++)
                if (notes[j].String == note.String && notes[j].Time > note.Time + 1e-4) { stop = Math.Min(stop, notes[j].Time); break; }
            // A chord is strummed: a few milliseconds from string to string.
            var strum = note.Chord >= 0 ? note.String * 0.006 : 0;
            Pluck(track, note, note.Time + strum - from, stop - from, sampleRate, output, delay, random);
        }
        var peak = 0f;
        foreach (var x in output) peak = MathF.Max(peak, MathF.Abs(x));
        if (peak > 1e-6f)
            for (var i = 0; i < output.Length; i++) output[i] *= Peak / peak;
        return output;
    }

    private static void Pluck(Track track, in Note note, double start, double stop, int rate, float[] output, float[] delay, Random random)
    {
        var first = (int)Math.Round(start * rate);
        if (first >= output.Length || stop <= start) return;
        var last = Math.Min(output.Length, (int)Math.Round((stop + Damp) * rate));
        var basePitch = ((note.Has(Technique.Harmonic) ? DetectionPlan.AttackPitch(note, track) : null) ?? track.Pitch(note)) + track.CentOffset / 100;
        var dead = note.Has(Technique.Mute);
        var palm = note.Has(Technique.PalmMute);
        var legato = note.Has(Technique.HammerOn) || note.Has(Technique.PullOff) || note.Has(Technique.Tap);
        var level = dead ? 0.35f : legato ? 0.55f : note.Has(Technique.Accent) ? 1.2f : 1f;
        // Lower strings ring longer; a palm mute or a dead note hardly at all.
        var t60 = dead ? 0.05 : palm ? 0.3 : 4.5 - 0.5 * note.String;
        var hz0 = Hz(basePitch);
        var period = rate / hz0;
        var loss = Math.Pow(10, -3 / (t60 * hz0)); // per trip round the string
        // The pick's burst: noise, darker for a palm mute or a dead note, softer for a hammer-on.
        var n = Math.Min(delay.Length, (int)Math.Ceiling(period) + 2);
        Array.Clear(delay);
        float smooth = 0;
        var tone = dead || palm ? 0.25f : legato ? 0.5f : 0.8f;
        for (var k = 0; k < n; k++)
        {
            var white = (float)(random.NextDouble() * 2 - 1);
            smooth += tone * (white - smooth);
            delay[k] = smooth * level;
        }
        var size = delay.Length;
        var write = n % size;
        double previous = 0;
        var stopAt = (int)Math.Round(stop * rate);
        for (var s = first; s < last; s++)
        {
            var t = note.Time + (s - first) / (double)rate;
            var length = rate / Hz(basePitch + Offset(note, t)) - 0.5; // the averaging filter adds half a sample
            length = Math.Clamp(length, 2, size - 2);
            // Read the string a fractional length back.
            var back = write - length;
            if (back < 0) back += size;
            var i0 = (int)back;
            var frac = back - i0;
            var a = delay[i0 % size];
            var b = delay[(i0 + 1) % size];
            var current = a + (b - a) * frac;
            var y = loss * 0.5 * (current + previous);
            previous = current;
            delay[write] = (float)y;
            write = (write + 1) % size;
            var gain = s < stopAt ? 1.0 : Math.Max(0, 1 - (s - stopAt) / (Damp * rate));
            output[s] += (float)(y * gain);
        }
    }

    /// <summary>Semitones away from the fretted pitch at <paramref name="t"/>: bend, slide, vibrato.</summary>
    private static double Offset(in Note note, double t)
    {
        var offset = 0.0;
        if (note.Bend is { Length: > 0 } bend)
        {
            if (t <= bend[0].Time) offset = t >= note.Time && bend[0].Time <= note.Time + 0.01 ? bend[0].Semitones : 0;
            else if (t >= bend[^1].Time) offset = bend[^1].Semitones;
            else
                for (var k = 1; k < bend.Length; k++)
                    if (t < bend[k].Time)
                    {
                        var u = (t - bend[k - 1].Time) / Math.Max(1e-6, bend[k].Time - bend[k - 1].Time);
                        offset = bend[k - 1].Semitones + (bend[k].Semitones - bend[k - 1].Semitones) * u;
                        break;
                    }
        }
        var slide = note.SlideTo >= 0 ? note.SlideTo : note.UnpitchedSlideTo;
        if (slide >= 0 && note.Sustain > 0)
        {
            // Rocksmith slides move over the last part of the sustain.
            var u = Math.Clamp((t - note.Time - note.Sustain * 0.4) / (note.Sustain * 0.6), 0, 1);
            offset += (slide - note.Fret) * u;
        }
        if (note.Has(Technique.Vibrato) && t > note.Time + 0.1) offset += 0.25 * Math.Sin(2 * Math.PI * 5.5 * (t - note.Time));
        return offset;
    }

    private static double Hz(double midi) => 440 * Math.Pow(2, (midi - 69) / 12);
}
