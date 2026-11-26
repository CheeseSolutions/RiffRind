using Fretbuzz.Songs;

namespace Fretbuzz.Game.Playback;

/// <summary>
/// A part's notes played by a synthesized electric guitar, as a dry pickup signal (what a cable would bring in), so a
/// tone can be heard on the part without the song and without playing (the song tones' Listen, through an engine
/// feed). Offline: renders a stretch at once, not for the audio thread.
/// <para>
/// Each note is a plucked string (a digital waveguide, extended Karplus-Strong): the pick's burst is shaped by where
/// it strikes the string, a one-pole loop filter makes the highs die before the fundamental, cubic interpolation keeps
/// the brightness the same at every pitch while the length follows bends, slides and vibrato, and a second, slightly
/// detuned loop (the string's other plane of motion) gives the slow beating and two-stage decay of a real string. The
/// pickup hears the string at one point (a comb) through its own resonance (a low-pass near 2 kHz). A new note
/// on a string stops the one ringing there; hammer-ons, pull-offs and taps start softer and darker without a pick
/// click; dead notes thud; palm mutes die quickly. Timing and force vary a little, chords are strummed.
/// </para>
/// </summary>
public static class PartSynth
{
    /// <summary>Peak level of the result: about what a guitar's pickup brings in.</summary>
    public const float Peak = 0.4f;
    /// <summary>How long a note without a sustain rings at most (it stops earlier at the next note on its string).</summary>
    private const double Ring = 2.5;
    /// <summary>How long a released string takes to fall silent (a finger damping it, not a fade).</summary>
    private const double Release = 0.03;
    /// <summary>A ringing string the pick strikes again: it dips under the pick (decaying this fast) for <see cref="Contact"/>.</summary>
    private const double Repick = 0.012, Contact = 0.004;
    /// <summary>
    /// A short note (no sustain in the chart) followed by another on its string: the finger lets go after this share of
    /// the gap and the string dies over <see cref="LetGo"/> (players damp short notes; a real take falls 20-35 dB
    /// between quick picks).
    /// </summary>
    private const double Held = 0.75, LetGo = 0.05;
    /// <summary>The pick scraping the string: a burst of a couple of milliseconds the pickup hears past its own low-pass.</summary>
    private const double ClickSeconds = 0.0025, ClickLevel = 0.12;
    private const double LowestHz = 25;
    /// <summary>Where the pickup sits, as a fraction of the string from the bridge (a neck pickup: a quarter; matched to a real DI take, whose 4th and 8th harmonics are missing).</summary>
    private const double PickupAt = 0.25;
    private const double PickupHz = 2000, PickupQ = 1.0;
    /// <summary>Noise in the pick's shape (a real pick isn't a clean triangle).</summary>
    private const double Noise = 0.03;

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
        var voice = new Voice(sampleRate);
        var clicks = new float[output.Length];
        for (var i = 0; i < notes.Length; i++)
        {
            var note = notes[i];
            // The string stops at the next note on it (or after its sustain, a moment after it for a short note).
            var stop = note.Time + Math.Max(note.Sustain + 0.05, note.Sustain > 0 ? 0 : Ring);
            var release = Release;
            for (var j = i + 1; j < notes.Length; j++)
                if (notes[j].String == note.String && notes[j].Time > note.Time + 1e-4)
                {
                    if (notes[j].Time > stop) break;
                    var legatoNext = notes[j].Has(Technique.HammerOn) || notes[j].Has(Technique.PullOff) || notes[j].Has(Technique.Tap);
                    if (legatoNext) (stop, release) = (notes[j].Time, Repick); // the other finger takes over at once
                    else if (note.Sustain < 0.05) (stop, release) = (note.Time + Held * (notes[j].Time - note.Time), LetGo);
                    else (stop, release) = (notes[j].Time - Contact, Repick);
                    break;
                }
            var start = note.Time + Strum(track, notes, i) + (random.NextDouble() * 2 - 1) * 0.004;
            voice.Pluck(track, note, start - from, stop - from, release, output, clicks, random);
        }
        PickupResonance(output, sampleRate);
        for (var i = 0; i < output.Length; i++) output[i] += clicks[i];
        var peak = 0f;
        foreach (var x in output) peak = MathF.Max(peak, MathF.Abs(x));
        if (peak > 1e-6f)
            for (var i = 0; i < output.Length; i++) output[i] *= Peak / peak;
        return output;
    }

    /// <summary>A chord's strings are struck one after the other: low to high on a down strum, high to low on an up strum.</summary>
    private static double Strum(Track track, Note[] notes, int index)
    {
        var note = notes[index];
        if (note.Chord < 0) return 0;
        int below = 0, count = 0;
        for (var j = index; j >= 0 && Math.Abs(notes[j].Time - note.Time) < 1e-4; j--) { count++; if (notes[j].String < note.String) below++; }
        for (var j = index + 1; j < notes.Length && Math.Abs(notes[j].Time - note.Time) < 1e-4; j++) count++;
        var up = note.Chord < track.Chords.Count && (track.Chords[note.Chord].Style & ChordStyle.StrumUp) != 0;
        var rank = up ? count - 1 - below : below;
        return rank * 0.005;
    }

    /// <summary>The pickup's coil and the cable: a resonant low-pass (RBJ biquad), and the DC taken out.</summary>
    private static void PickupResonance(float[] x, int rate)
    {
        var w = 2 * Math.PI * Math.Min(PickupHz, rate * 0.45) / rate;
        var alpha = Math.Sin(w) / (2 * PickupQ);
        var cos = Math.Cos(w);
        double a0 = 1 + alpha, b0 = (1 - cos) / 2 / a0, b1 = (1 - cos) / a0, b2 = b0, a1 = -2 * cos / a0, a2 = (1 - alpha) / a0;
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0, dcIn = 0, dcOut = 0;
        for (var i = 0; i < x.Length; i++)
        {
            double v = x[i];
            var y = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            (x2, x1, y2, y1) = (x1, v, y1, y);
            dcOut = y - dcIn + 0.9995 * dcOut;
            dcIn = y;
            x[i] = (float)dcOut;
        }
    }

    private static double Hz(double midi) => 440 * Math.Pow(2, (midi - 69) / 12);

    /// <summary>One string sounding (both planes of motion); reused from note to note.</summary>
    private sealed class Voice(int rate)
    {
        private readonly float[] _a = new float[(int)(rate / LowestHz) + 8], _b = new float[(int)(rate / LowestHz) + 8];
        private readonly float[] _burst = new float[(int)(rate / LowestHz) + 8];

        public void Pluck(Track track, in Note note, double start, double stop, double release, float[] output, float[] clicks, Random random)
        {
            var first = (int)Math.Round(start * rate);
            if (first < 0 || first >= output.Length || stop <= start) return;
            var stopAt = (int)Math.Round(stop * rate);
            var last = Math.Min(output.Length, stopAt + (int)(release * rate * 3));
            var basePitch = ((note.Has(Technique.Harmonic) ? DetectionPlan.AttackPitch(note, track) : null) ?? track.Pitch(note)) + track.CentOffset / 100;
            var dead = note.Has(Technique.Mute);
            var palm = note.Has(Technique.PalmMute);
            var legato = note.Has(Technique.HammerOn) || note.Has(Technique.PullOff) || note.Has(Technique.Tap);
            var level = (dead ? 0.4 : legato ? 0.5 : note.Has(Technique.Accent) ? 1.25 : 1) * (0.9 + 0.2 * random.NextDouble());
            // Lower strings ring longer; a palm mute or a dead note hardly at all.
            var t60 = dead ? 0.04 : palm ? 0.25 : 5.5 - 0.6 * note.String;
            // The loop filter: how much darker each trip round the string makes it.
            var damping = dead ? 0.85 : palm ? 0.6 : 0.12 + 0.03 * Math.Max(0, 3 - note.String);
            var hz0 = Hz(basePitch);
            var period = rate / hz0;
            var n = Math.Min(_burst.Length - 4, (int)Math.Ceiling(period));

            // The string's shape when the pick lets go: a triangle with its apex where it was struck (harmonics falling
            // 12 dB an octave, the ones with a node there missing), rounded by the pick's width, a little noise in it.
            var pickAt = period * (0.1 + 0.08 * random.NextDouble());
            var soft = dead || palm ? 0.25 : legato ? 0.35 : 0.08 - 0.04 * random.NextDouble() + 0.04;
            double mean = 0;
            for (var k = 0; k < n; k++)
            {
                var shape = k < pickAt ? k / pickAt : (n - k) / (n - pickAt);
                _burst[k] = (float)(shape + Noise * (random.NextDouble() * 2 - 1));
            }
            // The pick's width (and a finger's on legato): a few passes of a short smoothing filter, both ways.
            var passes = (int)Math.Round(1 + soft * 12);
            for (var pass = 0; pass < passes; pass++)
            {
                for (var k = 1; k < n; k++) _burst[k] = 0.5f * (_burst[k] + _burst[k - 1]);
                for (var k = n - 2; k >= 0; k--) _burst[k] = 0.5f * (_burst[k] + _burst[k + 1]);
            }
            for (var k = 0; k < n; k++) mean += _burst[k];
            mean /= n;
            var energy = 0.0;
            for (var k = 0; k < n; k++) { _burst[k] -= (float)mean; energy += _burst[k] * _burst[k]; }
            var scale = level / Math.Sqrt(Math.Max(1e-12, energy / n)) * 0.3;

            // Two planes: the second a little detuned, ringing longer, quieter.
            Array.Clear(_a);
            Array.Clear(_b);
            var size = _a.Length;
            for (var k = 0; k < n; k++)
            {
                _a[k] = (float)(_burst[k] * scale);
                _b[k] = (float)(_burst[k] * scale * 0.35);
            }
            var write = n;
            double lpA = 0, lpB = 0;
            var detune = Math.Pow(2, (0.6 + 0.6 * random.NextDouble()) / 1200);
            // The pick's scrape at the start (not on legato notes; a dead note is mostly scrape).
            var click = legato ? 0 : ClickLevel * level * (dead ? 1.5 : 1) * (0.7 + 0.6 * random.NextDouble());
            var clickLength = (int)(ClickSeconds * rate);
            double clickState = 0;

            for (var s = first; s < last; s++)
            {
                var t = note.Time + (s - first) / (double)rate;
                var hz = Hz(basePitch + Offset(note, t));
                // Released: the finger lifts and damps the string within a few hundredths of a second.
                var released = s >= stopAt;
                var gainScale = released ? Math.Pow(10, -3 / (release * hz)) : 1;
                var yA = Step(_a, ref lpA, ref write, hz, t60, damping, gainScale, advance: false);
                var yB = Step(_b, ref lpB, ref write, hz * detune, t60 * 1.6, damping, gainScale, advance: true);
                // The pickup hears the string at one point: the wave and its reflection from the bridge (a comb).
                var p = Math.Max(1, (int)Math.Round(rate / hz * PickupAt));
                var outA = yA - _a[(write - 1 - p + size) % size];
                var outB = yB - _b[(write - 1 - p + size) % size];
                var sample = outA + outB;
                if (click > 0 && s - first < clickLength)
                {
                    // High-passed noise under a quick decay.
                    var white = random.NextDouble() * 2 - 1;
                    clickState += 0.3 * (white - clickState);
                    clicks[s] += (float)(click * (white - clickState) * (1 - (s - first) / (double)clickLength));
                }
                output[s] += (float)sample;
            }
        }

        /// <summary>
        /// One sample of a loop: read the string a fractional length back (cubic Lagrange), filter, attenuate, write.
        /// The length leaves room for the filter's phase delay at the pitch, so the pitch stays true.
        /// </summary>
        private double Step(float[] line, ref double lp, ref int write, double hz, double t60, double p, double gainScale, bool advance)
        {
            var size = line.Length;
            var w = 2 * Math.PI * hz / rate;
            var filterDelay = Math.Atan2(p * Math.Sin(w), 1 - p * Math.Cos(w)) / w;
            var magnitude = (1 - p) / Math.Sqrt(1 - 2 * p * Math.Cos(w) + p * p);
            var loss = Math.Pow(10, -3 / (t60 * hz)) / magnitude * gainScale;
            var length = Math.Clamp(rate / hz - filterDelay, 3, size - 4);
            var back = write - length;
            while (back < 1) back += size;
            var i = (int)back;
            var f = back - i;
            double xm = line[(i - 1) % size], x0 = line[i % size], x1 = line[(i + 1) % size], x2 = line[(i + 2) % size];
            var read = xm * (-f * (f - 1) * (f - 2) / 6) + x0 * ((f + 1) * (f - 1) * (f - 2) / 2)
                     + x1 * (-(f + 1) * f * (f - 2) / 2) + x2 * ((f + 1) * f * (f - 1) / 6);
            lp = (1 - p) * read + p * lp;
            var y = Math.Clamp(loss, 0, 0.99999) * lp;
            line[write] = (float)y;
            if (advance) write = (write + 1) % size;
            return y;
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
                        // Eased, as a finger pushes a string.
                        var u = (t - bend[k - 1].Time) / Math.Max(1e-6, bend[k].Time - bend[k - 1].Time);
                        u = u * u * (3 - 2 * u);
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
        if (note.Has(Technique.Vibrato) && t > note.Time + 0.15) offset += 0.2 * Math.Sin(2 * Math.PI * 5.5 * (t - note.Time));
        return offset;
    }
}
