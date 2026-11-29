using Fretbuzz.Music;
using Fretbuzz.Songs;
using System.Numerics.Tensors;

namespace Fretbuzz.Songs.Audio;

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
/// click; dead notes thud; palm mutes die quickly (with a dead note's flag too, choked: the heel too far in); natural
/// harmonics ring pure and long at their node's pitch; pinch harmonics squeal a 3rd partial over a weak note;
/// tremolo-picked notes are many quick picks; staccato notes are stopped short; accents are louder. Timing and force vary a little, chords are strummed.
/// </para>
/// </summary>
public static class PartSynth
{
    /// <summary>Peak level of the result: a real DI take's level (its notes sit about 23 dB under full scale, rms).</summary>
    public const float Peak = 0.53f;
    /// <summary>How long a note without a sustain rings at most (it stops earlier at the next note on its string).</summary>
    private const double Ring = 1.2;
    /// <summary>
    /// After its charted sustain a string isn't stopped dead: it rings out over this long (T60). Real takes ring into
    /// the next note; a synth that went silent between notes sounded "very clean".
    /// </summary>
    private const double RingOut = 1.0;
    /// <summary>A ringing string the pick strikes again: it dips under the pick (decaying this fast) for <see cref="Contact"/>.</summary>
    private const double Repick = 0.012, Contact = 0.004;
    /// <summary>
    /// Quick repeats on a string (a short note, the next under <see cref="Quick"/> later): the finger lets go after
    /// <see cref="Held"/> of the gap and the string dies over <see cref="LetGo"/> (a beginner's DI falls 20-35 dB
    /// between quick picks). Slower notes ring up to the next pick (a lesson take: -25 dB 1.7 s on).
    /// </summary>
    private const double Quick = 0.5, Held = 0.75, LetGo = 0.05;
    /// <summary>The attack's rise (a pick lets go of the string over a few milliseconds: 5 ms in real takes, no click).</summary>
    private const double RiseMin = 0.002, RiseMax = 0.0045;
    /// <summary>
    /// The string's stiffness: allpass stages in the loop make higher partials go round faster, so they sit sharp of
    /// exact multiples as on a real string (a real take: +2 cents at the 3rd partial to +25 at the 12th, against the 2nd).
    /// </summary>
    private const int Stiffness = 8;
    private const double StiffnessCoefficient = -0.5;
    /// <summary>How much of the wave's reflection the pickup hears: a real pickup is wide, its notches are shallow.</summary>
    private const double PickupDepth = 0.5;
    /// <summary>The floor of a real input: 50 Hz hum and its odd harmonics, and hiss (measured on DI takes, about -85 dBFS).</summary>
    private const double HumDb = -92, HissDb = -92;
    /// <summary>Slow pitch drift of a held string, cents rms (a real take: 0.3).</summary>
    private const double Drift = 0.3;
    private const double LowestHz = 25;
    /// <summary>The open strings ringing along (<see cref="Sympathetic"/>): how long they ring, how much of the bridge they hear, how loud.</summary>
    private const double SympatheticT60 = 3, SympatheticCoupling = 0.02, SympatheticLevel = 0.5;
    /// <summary>Where the pickup sits, as a fraction of the string from the bridge (a neck pickup: a quarter; matched to a real DI take, whose 4th and 8th harmonics are missing).</summary>
    private const double PickupAt = 0.25;
    private const double PickupHz = 1600, PickupQ = 0.8;
    /// <summary>Noise in the pick's shape (a real pick isn't a clean triangle).</summary>
    private const double Noise = 0.03;
    /// <summary>Tremolo picking: picks a second (a fast player's sixteenths at 200 bpm), each a little off the grid.</summary>
    private const double TremoloRate = 13, TremoloJitter = 0.004;
    /// <summary>A staccato note: the hand stops it this soon (or halfway to the next note, if that comes sooner).</summary>
    private const double StaccatoHold = 0.12;
    /// <summary>
    /// A pinch harmonic: the thumb catches the string at a node of its 3rd partial (19 half steps up) right after the
    /// pick; the fretted note is still there, much weaker.
    /// </summary>
    private const int PinchInterval = 19;
    private const double PinchFundamental = 0.2;

    /// <summary>
    /// The notes of <paramref name="track"/> that start in [<paramref name="from"/>, <paramref name="to"/>), mono at
    /// <paramref name="sampleRate"/>, from <paramref name="from"/> on (sample 0 is that time), plus their ring-out.
    /// </summary>
    public static float[] Render(Track track, double from, double to, int sampleRate, int seed = 1)
    {
        var notes = Expand(track.Notes.Where(n => n.Time >= from && n.Time < to && n.String < track.Tuning.Length), seed)
            .OrderBy(n => n.Time).ThenBy(n => n.String).ToArray();
        var length = (int)Math.Ceiling((to - from + 1.0) * sampleRate);
        var output = new float[Math.Max(1, length)];
        if (notes.Length == 0) return output;
        var random = new Random(seed);
        var voice = new Voice(sampleRate);
        var busy = new List<(int String, int From, int To)>();
        // A note tied from the one before it on its string (a slide's landing) isn't picked again: the string goes on.
        var tied = new bool[notes.Length];
        for (var i = 0; i < notes.Length; i++)
            if (notes[i].Has(Technique.LinkNext))
                for (var j = i + 1; j < notes.Length; j++)
                    if (notes[j].String == notes[i].String && notes[j].Time > notes[i].Time + 1e-4) { tied[j] = true; break; }
        for (var i = 0; i < notes.Length; i++)
        {
            var note = notes[i];
            // The string stops at the next note on it (or after its sustain, a moment after it for a short note).
            var stop = note.Time + Math.Max(note.Sustain + 0.05, note.Sustain > 0 ? 0 : Ring);
            var release = RingOut;
            for (var j = i + 1; j < notes.Length; j++)
                if (notes[j].String == note.String && notes[j].Time > note.Time + 1e-4)
                {
                    if (notes[j].Time > stop) break;
                    var legatoNext = notes[j].Has(Technique.HammerOn) || notes[j].Has(Technique.PullOff) || notes[j].Has(Technique.Tap) || tied[j];
                    if (note.Has(Technique.Staccato)) break; // stopped by the hand already, below
                    if (legatoNext) (stop, release) = (notes[j].Time, Repick); // the other finger takes over at once
                    else if (note.Sustain < 0.05 && notes[j].Time - note.Time < Quick) (stop, release) = (note.Time + Held * (notes[j].Time - note.Time), LetGo);
                    else (stop, release) = (notes[j].Time - Contact, Repick); // rings up to the pick, which stops it
                    break;
                }
            if (note.Has(Technique.Staccato))
            {
                var next = notes.Skip(i + 1).FirstOrDefault(x => x.String == note.String && x.Time > note.Time + 1e-4);
                var gap = next.Time > note.Time ? next.Time - note.Time : double.MaxValue;
                (stop, release) = (note.Time + Math.Min(StaccatoHold, gap / 2), LetGo);
            }
            // Never before the stretch: a note right at its start jittered earlier would be lost (a lesson's first note).
            var start = Math.Max(from, note.Time + Strum(track, notes, i) + (random.NextDouble() * 2 - 1) * 0.004);
            if (note.Has(Technique.PinchHarmonic))
            {
                // The squeal: the 3rd partial, bright; under it the fretted note, weak.
                voice.Pluck(track, note, start - from, stop - from, release, output, random, pitch: track.Pitch(note) + PinchInterval, level: 0.9, bell: false);
                voice.Pluck(track, note, start - from, stop - from, release, output, random, level: PinchFundamental);
            }
            else voice.Pluck(track, note, start - from, stop - from, release, output, random, tied: tied[i]);
            busy.Add((note.String, (int)((start - from) * sampleRate), (int)((stop - from + release * 0.3) * sampleRate)));
        }
        Sympathetic(track, output, busy, sampleRate);
        PickupResonance(output, sampleRate);
        var peak = MathF.Abs(TensorPrimitives.MaxMagnitude<float>(output));
        if (peak > 1e-6f) TensorPrimitives.Multiply(output, Peak / peak, output);
        AddFloor(output, sampleRate, random);
        return output;
    }

    /// <summary>
    /// Notes as picked: a tremolo-picked note is many short picks of its pitch, over its sustain, each a little off the
    /// grid (a real hand is never exact). The rest pass through.
    /// </summary>
    private static IEnumerable<Note> Expand(IEnumerable<Note> notes, int seed)
    {
        var random = new Random(seed + 7);
        foreach (var note in notes)
        {
            if (!note.Has(Technique.Tremolo) || note.Sustain < 2 / TremoloRate)
            {
                yield return note;
                continue;
            }
            var count = (int)Math.Floor(note.Sustain * TremoloRate);
            var step = note.Sustain / count;
            for (var k = 0; k < count; k++)
            {
                var jitter = k == 0 ? 0 : (random.NextDouble() * 2 - 1) * TremoloJitter;
                yield return note with
                {
                    Time = note.Time + k * step + jitter, Sustain = 0,
                    Techniques = note.Techniques & ~Technique.Tremolo,
                    Bend = null, SlideTo = -1,
                };
            }
        }
    }

    /// <summary>
    /// The strings nobody plays ring along: each open string is a loop the bridge feeds with what sounds (it answers
    /// where its own harmonics meet the notes'), damped by the hand while a note plays on it. A real take is never
    /// silent between notes (26 dB under the note before each pick on a slow lesson, 14 dB through a fuzz); without
    /// this the synth was 65 dB under (53 through the fuzz), and a drive gated it.
    /// </summary>
    private static void Sympathetic(Track track, float[] output, List<(int String, int From, int To)> busy, int rate)
    {
        var drive = (float[])output.Clone();
        var line = new float[(int)(rate / LowestHz) + 4];
        for (var str = 0; str < track.Tuning.Length; str++)
        {
            var hz = Hz(track.Pitch(new Note(0, str, 0)) + track.CentOffset / 100);
            var period = rate / hz;
            var size = (int)Math.Ceiling(period) + 2;
            Array.Clear(line);
            var free = Math.Pow(10, -3 / (SympatheticT60 * hz));
            var held = Math.Pow(10, -3 / (0.05 * hz));
            var mutes = busy.Where(b => b.String == str).OrderBy(b => b.From).ToArray();
            int write = 0, m = 0;
            double lp = 0, gain = free;
            for (var i = 0; i < output.Length; i++)
            {
                while (m < mutes.Length && mutes[m].To < i) m++;
                var target = m < mutes.Length && mutes[m].From <= i ? held : free;
                gain += (target - gain) * 0.01;
                // A fractional read a period back (linear), a gentle loop low-pass.
                var back = write - period;
                while (back < 0) back += size;
                var i0 = (int)back;
                var frac = back - i0;
                var read = line[i0 % size] * (1 - frac) + line[(i0 + 1) % size] * frac;
                lp = 0.7 * read + 0.3 * lp;
                var y = gain * lp + SympatheticCoupling * drive[i];
                line[write] = (float)y;
                write = (write + 1) % size;
                output[i] += (float)(y * SympatheticLevel);
            }
        }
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

    private static double Hz(double midi) => Notes.Frequency(midi);

    /// <summary>A real input's floor: mains hum (50 Hz, odd harmonics weaker) and a little hiss, never digital silence.</summary>
    private static void AddFloor(float[] x, int rate, Random random)
    {
        var hum = Math.Pow(10, HumDb / 20);
        var hiss = Math.Pow(10, HissDb / 20) * Math.Sqrt(3);
        for (var i = 0; i < x.Length; i++)
        {
            var t = i / (double)rate;
            var h = Math.Sin(2 * Math.PI * 50 * t) + 0.2 * Math.Sin(2 * Math.PI * 150 * t + 1) + 0.3 * Math.Sin(2 * Math.PI * 250 * t + 2);
            x[i] += (float)(hum * h + hiss * (random.NextDouble() * 2 - 1));
        }
    }

    /// <summary>The phase delay in samples, at <paramref name="w"/> rad/sample, of a first-order allpass (a + z⁻¹)/(1 + a z⁻¹).</summary>
    private static double AllpassDelay(double a, double w)
    {
        var phase = Math.Atan2(-Math.Sin(w), a + Math.Cos(w)) - Math.Atan2(-a * Math.Sin(w), 1 + a * Math.Cos(w));
        return -phase / w;
    }

    /// <summary>One string sounding (both planes of motion); reused from note to note.</summary>
    private sealed class Voice(int rate)
    {
        private readonly float[] _a = new float[(int)(rate / LowestHz) + 8], _b = new float[(int)(rate / LowestHz) + 8];
        private readonly float[] _burst = new float[(int)(rate / LowestHz) + 8];
        private readonly double[] _stiffA = new double[2 * Stiffness], _stiffB = new double[2 * Stiffness];

        /// <param name="pitch">Another pitch than the note's (a pinch harmonic's partial).</param>
        /// <param name="level">Louder or softer than the note would be.</param>
        /// <param name="bell">Sounded as a harmonic: a round attack with few partials, ringing long (natural harmonics).</param>
        public void Pluck(Track track, in Note note, double start, double stop, double release, float[] output, Random random,
            double? pitch = null, double level = 1, bool? bell = null, bool tied = false)
        {
            var first = (int)Math.Round(start * rate);
            if (first < 0 || first >= output.Length || stop <= start) return;
            var stopAt = (int)Math.Round(stop * rate);
            var last = Math.Min(output.Length, stopAt + (int)(release * rate * 3));
            // A harmonic at a fret without a known node (a tapped one, 12 frets over the fretted note) rings at that fret's pitch.
            var harmonic = bell ?? note.Has(Technique.Harmonic);
            var basePitch = (pitch ?? (harmonic && pitch is null ? track.AttackPitch(note) : null) ?? track.Pitch(note)) + track.CentOffset / 100;
            var palm = note.Has(Technique.PalmMute);
            // Both flags: the heel too far onto the strings, the pitch choked away (a palm mute's usual mistake).
            var choked = palm && note.Has(Technique.Mute);
            var dead = note.Has(Technique.Mute) && !choked;
            var legato = note.Has(Technique.HammerOn) || note.Has(Technique.PullOff) || note.Has(Technique.Tap) || tied;
            level *= (tied ? 1.4 : 1) * (dead ? 0.4 : choked ? 0.55 : harmonic ? 0.6 : legato ? 0.5 : note.Has(Technique.Accent) ? 1.6 : 1) * (0.9 + 0.2 * random.NextDouble());
            // Lower strings ring longer; a palm mute or a dead note hardly at all; a harmonic (only high partials left) long.
            var t60 = dead ? 0.04 : choked ? 0.15 : palm ? 0.6 : harmonic ? 8 : 12 - 1.2 * note.String; // a real take: the fundamental loses 3 dB in 0.6 s
            // The loop filter: how much darker each trip round the string makes it.
            var damping = dead ? 0.85 : choked ? 0.8 : palm ? 0.6 : harmonic ? 0.55 : 0.12 + 0.03 * Math.Max(0, 3 - note.String);
            var hz0 = Hz(basePitch);
            var period = rate / hz0;
            var n = Math.Min(_burst.Length - 4, (int)Math.Ceiling(period));

            // The string's shape when the pick lets go: a triangle with its apex where it was struck (harmonics falling
            // 12 dB an octave, the ones with a node there missing), rounded by the pick's width, a little noise in it.
            var pickAt = period * (0.1 + 0.08 * random.NextDouble());
            // A harmonic's string is touched at a node: what's left is nearly a sine, started gently.
            var soft = harmonic ? 1.2 : dead || palm ? 0.25 : legato ? 0.35 : 0.08 - 0.04 * random.NextDouble() + 0.04;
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
            Array.Clear(_stiffA);
            Array.Clear(_stiffB);
            var rise = (int)((RiseMin + (RiseMax - RiseMin) * random.NextDouble()) * rate);
            double drift = 0, driftTarget = 0;
            var detune = Math.Pow(2, (0.6 + 0.6 * random.NextDouble()) / 1200);

            for (var s = first; s < last; s++)
            {
                var t = note.Time + (s - first) / (double)rate;
                // A held string drifts a little (a new target every 50 ms, followed smoothly).
                if ((s - first) % (rate / 20) == 0) driftTarget = Drift * 1.7 * (random.NextDouble() * 2 - 1);
                drift += (driftTarget - drift) * 0.0005;
                var hz = Hz(basePitch + Offset(note, t) + drift / 100);
                // Released: the finger lifts and damps the string within a few hundredths of a second.
                var released = s >= stopAt;
                var gainScale = released ? Math.Pow(10, -3 / (release * hz)) : 1;
                var yA = Step(_a, ref lpA, _stiffA, ref write, hz, t60, damping, gainScale, advance: false);
                var yB = Step(_b, ref lpB, _stiffB, ref write, hz * detune, t60 * 1.6, damping, gainScale, advance: true);
                // The pickup hears the string around one point: the wave and part of its reflection (a shallow comb).
                var p = Math.Max(1, (int)Math.Round(rate / hz * PickupAt));
                var outA = yA - PickupDepth * _a[(write - 1 - p + size) % size];
                var outB = yB - PickupDepth * _b[(write - 1 - p + size) % size];
                var sample = outA + outB;
                // The pick lets go over a few milliseconds.
                var k = s - first;
                if (k < rise) sample *= 0.5 - 0.5 * Math.Cos(Math.PI * k / rise);
                output[s] += (float)sample;
                // Gone after its end: no need to run the loops on (a whole song's notes would cost seconds).
                if (released && (s - stopAt) % 256 == 255)
                {
                    if (Math.Abs(sample) < 1e-6 && Math.Abs(_a[(write + size / 2) % size]) < 1e-6 && Math.Abs(_b[(write + size / 2) % size]) < 1e-6) break;
                }
            }
        }

        /// <summary>
        /// One sample of a loop: read the string a fractional length back (cubic Lagrange), filter, attenuate, write.
        /// The length leaves room for the filter's phase delay at the pitch, so the pitch stays true.
        /// </summary>
        private double Step(float[] line, ref double lp, double[] stiff, ref int write, double hz, double t60, double p, double gainScale, bool advance)
        {
            var size = line.Length;
            var w = 2 * Math.PI * hz / rate;
            var filterDelay = Math.Atan2(p * Math.Sin(w), 1 - p * Math.Cos(w)) / w;
            var magnitude = (1 - p) / Math.Sqrt(1 - 2 * p * Math.Cos(w) + p * p);
            var loss = Math.Pow(10, -3 / (t60 * hz)) / magnitude * gainScale;
            var stiffDelay = Stiffness * AllpassDelay(StiffnessCoefficient, w);
            var length = Math.Clamp(rate / hz - filterDelay - stiffDelay, 3, size - 4);
            var back = write - length;
            while (back < 1) back += size;
            var i = (int)back;
            var f = back - i;
            double xm = line[(i - 1) % size], x0 = line[i % size], x1 = line[(i + 1) % size], x2 = line[(i + 2) % size];
            var read = xm * (-f * (f - 1) * (f - 2) / 6) + x0 * ((f + 1) * (f - 1) * (f - 2) / 2)
                     + x1 * (-(f + 1) * f * (f - 2) / 2) + x2 * ((f + 1) * f * (f - 1) / 6);
            lp = (1 - p) * read + p * lp;
            // The stiffness: allpass stages (state: input, output per stage).
            var v = lp;
            for (var st = 0; st < Stiffness; st++)
            {
                var o = StiffnessCoefficient * v + stiff[2 * st] - StiffnessCoefficient * stiff[2 * st + 1];
                stiff[2 * st] = v;
                stiff[2 * st + 1] = o;
                v = o;
            }
            var y = Math.Clamp(loss, 0, 0.99999) * v;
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
        var slide = note.SlideTarget;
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
