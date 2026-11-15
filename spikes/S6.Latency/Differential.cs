namespace S6.Latency;

/// <summary>
/// Acoustic differential method. One microphone hears the unamplified pluck of the strings first and
/// the amplified copy from the speaker a few ms later, both on the same clock. The time between the
/// two onsets is guitar → speaker latency (the mic's own latency cancels out). Subtract ~2.9 ms per metre
/// of mic–speaker distance (minus the mic–string distance).
/// </summary>
internal static class Differential
{
    public sealed record Event(double TimeS, double PluckMs, double GapMs, double PluckDb, double AmpDb);

    /// <param name="minGapMs">Shortest plausible system latency; onsets closer than this are merged.</param>
    /// <param name="maxGapMs">Longest plausible system latency.</param>
    public static List<Event> Analyze(float[] x, int rate, double minGapMs = 1.5, double maxGapMs = 80)
    {
        var env = Envelope(x, rate);
        var onsets = Onsets(env, rate);
        var events = new List<Event>();
        var minGap = (int)(minGapMs * rate / 1000);
        var maxGap = (int)(maxGapMs * rate / 1000);
        var i = 0;
        while (i < onsets.Count)
        {
            // The first onset after silence is the pluck; the amplified copy is the next onset that is
            // louder than the pluck, within the plausible latency window.
            var pluck = onsets[i];
            var j = i + 1;
            (int Index, float Peak)? amp = null;
            while (j < onsets.Count && onsets[j].Index - pluck.Index <= maxGap)
            {
                if (onsets[j].Index - pluck.Index >= minGap && onsets[j].Peak > pluck.Peak * 1.5f) { amp = onsets[j]; break; }
                j++;
            }
            if (amp is { } a)
            {
                events.Add(new Event(pluck.Index / (double)rate, pluck.Index * 1000.0 / rate,
                    (a.Index - pluck.Index) * 1000.0 / rate, Db(pluck.Peak), Db(a.Peak)));
                // Skip the ringing of this note.
                var until = a.Index + rate / 5;
                while (j < onsets.Count && onsets[j].Index < until) j++;
            }
            i = Math.Max(j, i + 1);
        }
        return events;
    }

    private static double Db(float v) => 20 * Math.Log10(Math.Max(v, 1e-9));

    /// <summary>High-passed (removes rumble / handling noise), rectified, ~0.25 ms peak-hold envelope.</summary>
    private static float[] Envelope(float[] x, int rate)
    {
        var env = new float[x.Length];
        // One-pole high-pass at ~300 Hz.
        var a = (float)Math.Exp(-2 * Math.PI * 300 / rate);
        float prevX = 0, prevY = 0, e = 0;
        var release = (float)Math.Exp(-1.0 / (0.00025 * rate));
        for (var i = 0; i < x.Length; i++)
        {
            var y = a * (prevY + x[i] - prevX);
            prevX = x[i]; prevY = y;
            var r = Math.Abs(y);
            e = r > e ? r : e * release;
            env[i] = e;
        }
        return env;
    }

    /// <summary>
    /// An onset is where the envelope rises above 4× the recent background (median of the previous ~50 ms
    /// approximated by a slow follower) and above an absolute floor. Its time is refined to the first sample
    /// above 20 % of the local peak, which is less sensitive to the rise time of each sound.
    /// </summary>
    private static List<(int Index, float Peak)> Onsets(float[] env, int rate)
    {
        var result = new List<(int, float)>();
        float bg = env.Length > 0 ? env[0] : 0;
        var bgCoef = (float)Math.Exp(-1.0 / (0.05 * rate));
        var floor = 0.002f;
        var refractory = (int)(0.0012 * rate);
        var last = -refractory;
        for (var i = 1; i < env.Length; i++)
        {
            var trigger = env[i] > Math.Max(4 * bg, floor) && env[i - 1] <= Math.Max(4 * bg, floor);
            if (trigger && i - last >= refractory)
            {
                // Peak within the next 1 ms.
                var end = Math.Min(env.Length, i + rate / 1000);
                float peak = 0;
                for (var k = i; k < end; k++) peak = Math.Max(peak, env[k]);
                // Walk back to the first sample above 20 % of that peak.
                var start = i;
                while (start > 0 && start > i - rate / 500 && env[start - 1] > 0.2f * peak) start--;
                result.Add((start, peak));
                last = i;
                bg = Math.Max(bg, peak * 0.2f); // a loud event lifts the background so its tail doesn't retrigger
            }
            bg = env[i] < bg ? env[i] + (bg - env[i]) * bgCoef : bg + (env[i] - bg) * (1 - bgCoef) * 0.02f;
        }
        return result;
    }

    /// <summary>Synthetic recording: quiet "pluck" bursts followed by a louder, filtered copy after <paramref name="gapMs"/>.</summary>
    public static float[] Synthesize(int rate, double gapMs, int events, double jitterMs = 0.2, double noise = 0.0005, int seed = 1)
    {
        var rng = new Random(seed);
        var x = new float[rate * (events + 1)];
        for (var n = 0; n < events; n++)
        {
            var t0 = rate / 2 + n * rate + rng.Next(rate / 4);
            var gap = (int)((gapMs + (rng.NextDouble() - 0.5) * 2 * jitterMs) * rate / 1000);
            for (var k = 0; k < rate / 3; k++)
            {
                var decay = Math.Exp(-k / (0.08 * rate));
                var tone = Math.Sin(2 * Math.PI * 196 * k / rate) + 0.5 * Math.Sin(2 * Math.PI * 392 * k / rate) + 0.3 * Math.Sin(2 * Math.PI * 1180 * k / rate);
                var click = k < rate / 2000 ? (rng.NextDouble() - 0.5) * 2 : 0; // pick transient
                var s = (float)((tone * 0.6 + click) * decay);
                if (t0 + k < x.Length) x[t0 + k] += 0.02f * s;          // acoustic string sound, quiet
                if (t0 + gap + k < x.Length) x[t0 + gap + k] += 0.3f * s; // amplified copy, loud
            }
        }
        for (var i = 0; i < x.Length; i++) x[i] += (float)((rng.NextDouble() - 0.5) * 2 * noise);
        return x;
    }
}
