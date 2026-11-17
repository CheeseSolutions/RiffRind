namespace Fretbuzz.TechniqueTour;

/// <summary>
/// The tour's audio: a click on every beat (accented downbeats) and, in the listen parts, a simple additive guitar
/// that plays each technique: bends and slides move the pitch, hammer-ons and tied notes skip the pick, palm mutes
/// are damped, dead notes are a click, harmonics ring at their node's pitch.
/// </summary>
static class Synth
{
    public const int Rate = 48000;
    static readonly int[] Open = [40, 45, 50, 55, 59, 64];
    enum Kind { Normal, Palm, Dead, Harmonic, Pinch }

    /// <param name="everything">Play the "your turn" parts too (a perfect take for testing detection).</param>
    public static float[] Render(Tour tour, bool everything = false)
    {
        var x = new float[(int)(tour.Length * Rate)];
        Clicks(x, tour);
        var notes = tour.Notes.OrderBy(n => n.Time).ToList();
        for (var i = 0; i < notes.Count; i++)
        {
            var p = notes[i];
            if (!p.Listen && !everything) continue;
            var n = p.Note;
            // Rings until the next note on the string (or its sustain, at least most of a beat).
            var next = notes.Skip(i + 1).FirstOrDefault(q => q.Note.String == n.String && q.Time > p.Time + 1e-3)?.Time ?? double.MaxValue;
            var dur = Math.Min(Math.Max(n.Len, tour.Beat * 0.9), next - p.Time);
            var tied = i > 0 && notes.Take(i).LastOrDefault(q => q.Note.String == n.String) is { } prev && (prev.Note.Link || n.HammerOn || n.PullOff);
            var strum = p.Chord >= 0 ? n.String * 0.012 : 0;   // a down strum, low to high
            var start = p.Time + strum;
            var kind = n.Mute ? Kind.Dead : n.PalmMute ? Kind.Palm : n.Harmonic ? Kind.Harmonic : n.Pinch ? Kind.Pinch : Kind.Normal;
            var amp = (n.Accent ? 0.32 : 0.22) * (p.Chord >= 0 ? 0.6 : 1) * (tied && !n.Tap ? 0.7 : 1);
            var pitch = Pitch(n, tour.Beat);
            if (n.Tremolo)
                for (var t = 0.0; t < dur - 0.02; t += tour.Beat / 4)
                    Voice(x, start + t, tour.Beat / 4, _ => pitch(t), kind, amp * 0.8, pick: true);
            else Voice(x, start, dur, pitch, kind, amp, pick: !tied || n.Tap);
        }
        // Normalize to -3 dBFS.
        var peak = x.Max(Math.Abs);
        if (peak > 0) for (var i = 0; i < x.Length; i++) x[i] *= (float)(0.7 / peak);
        return x;
    }

    static void Clicks(float[] x, Tour tour)
    {
        var beats = (int)(tour.Length / tour.Beat);
        for (var b = 0; b < beats; b++)
        {
            var accent = b % Tour.BeatsPerBar == 0;
            var f = accent ? 1600 : 1100;
            var start = (int)(b * tour.Beat * Rate);
            for (var i = 0; i < Rate / 50 && start + i < x.Length; i++)
                x[start + i] += (float)((accent ? 0.16 : 0.1) * Math.Sin(2 * Math.PI * f * i / Rate) * Math.Exp(-i / (Rate * 0.004)));
        }
    }

    /// <summary>The note's sounding pitch over time (seconds from its attack): bends, slides, slide outs, vibrato, harmonics.</summary>
    static Func<double, double> Pitch(N n, double beat)
    {
        double basePitch = Open[n.String] + n.Fret;
        if (n.Harmonic) basePitch = Open[n.String] + n.Fret switch { 12 => 12, 7 or 19 => 19, 5 or 24 => 24, 4 or 9 => 28, _ => 12 };
        if (n.Pinch) basePitch += 19;
        var len = Math.Max(n.Len, 0.01);
        return t =>
        {
            var m = basePitch;
            if (n.Bend is { Length: > 0 } bend)
            {
                var tb = t / beat;
                var step = bend[0].Step;
                for (var k = 1; k < bend.Length; k++)
                    if (tb <= bend[k].Beat) { var a = bend[k - 1]; var b = bend[k]; step = a.Step + (b.Step - a.Step) * Math.Clamp((tb - a.Beat) / Math.Max(1e-6, b.Beat - a.Beat), 0, 1); break; }
                    else step = bend[k].Step;
                m += step;
            }
            if (n.SlideTo >= 0) m += (n.SlideTo - n.Fret) * Math.Clamp((t - len * 0.3) / (len * 0.6), 0, 1);
            if (n.SlideOut >= 0) m += (n.SlideOut - n.Fret) * Math.Clamp((t - len * 0.5) / (len * 0.5), 0, 1);
            if (n.Vibrato) m += 0.3 * Math.Sin(2 * Math.PI * 5.5 * t) * Math.Clamp((t - 0.15) / 0.2, 0, 1);
            return m;
        };
    }

    static void Voice(float[] x, double time, double dur, Func<double, double> midiAt, Kind kind, double amp, bool pick)
    {
        var start = (int)(time * Rate);
        var random = new Random(start);
        if (kind == Kind.Dead)
        {
            // A muffled click: band-limited noise and a low thump.
            double lp = 0;
            for (var i = 0; i < Rate * 0.05 && start + i < x.Length; i++)
            {
                var t = i / (double)Rate;
                lp += 0.25 * ((random.NextDouble() * 2 - 1) - lp);
                x[start + i] += (float)(amp * (1.4 * lp * Math.Exp(-t * 90) + 0.5 * Math.Sin(2 * Math.PI * 90 * t) * Math.Exp(-t * 60)));
            }
            return;
        }
        if (kind == Kind.Palm) dur = Math.Min(dur, 0.22);
        var phases = new double[16];
        var length = (int)((dur + 0.03) * Rate);
        for (var i = 0; i < length && start + i < x.Length; i++)
        {
            var t = i / (double)Rate;
            var f0 = 440 * Math.Pow(2, (midiAt(t) - 69) / 12);
            var release = t < dur ? 1 : Math.Exp(-(t - dur) * 200);
            var attack = pick ? 1 : Math.Min(1, t / 0.004);
            double v = 0;
            for (var h = 1; h <= 15; h++)
            {
                var f = h * f0 * Math.Sqrt(1 + 0.00008 * h * h);
                phases[h] += 2 * Math.PI * f / Rate;
                if (f > 9000) continue;
                double a = kind switch
                {
                    Kind.Harmonic => h == 1 ? 1 : h == 2 ? 0.15 : h == 3 ? 0.05 : 0,
                    Kind.Pinch => h == 1 ? 1 : h == 2 ? 0.4 : 0.1 / h,
                    Kind.Palm => Math.Exp(-t * (8 + 3 * h)) / Math.Pow(h, 1.6),
                    _ => Math.Exp(-t * (0.9 + 0.35 * h)) / h,
                };
                if (kind is Kind.Harmonic or Kind.Pinch) a *= Math.Exp(-t * 1.2);
                v += a * Math.Sin(phases[h] + h);
            }
            var click = pick && i < Rate / 400 ? (random.NextDouble() * 2 - 1) * Math.Exp(-t * 3000) * 0.5 : 0;
            x[start + i] += (float)(amp * (v * release * attack + click));
        }
    }
}
