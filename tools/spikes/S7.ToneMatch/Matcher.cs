/// <summary>
/// Assembles a chain that makes the dry guitar (<paramref name="di"/>: a real DI or the synthesized part) sound like
/// the target, by trying chains and comparing <see cref="Features"/>. What keeps it from building bogus chains:
/// <list type="bullet">
/// <item>One slot per job, in the order rigs are wired: compressor → drive pedal → amp → cabinet → EQ → one
/// modulation → one delay → one reverb. Nine blocks at most.</item>
/// <item>Each stage looks only at the features its effects change (gain: how notes fade and stay bright; modulation:
/// the wobble of held notes; delay and reverb: what is left after a note), so stages don't trade errors.</item>
/// <item>The EQ isn't searched: it is the difference left between the two spectra, and a block is only added when it
/// brings the loss down by a margin.</item>
/// <item>Rates and times are read off the target (the peak of the modulation spectrum, the bump in the echo profile)
/// and only refined by trying.</item>
/// </list>
/// </summary>
sealed class Matcher(float[] di, IReadOnlyList<ScoreNote> notes, Features target, bool bass, Action<string> log)
{
    /// <summary>The target is a full mix: other instruments colour the spectrum, so the EQ is trusted less.</summary>
    public bool InMix;
    public int Evaluations;

    private static readonly float[] EqHz = [50, 100, 200, 400, 800, 1600, 3200, 6400];
    private static readonly string[] Modulations = ["chorus", "flanger", "phaser", "vibe", "tremolo", "rotary"];
    private static readonly string[] Times = ["delay", "tape", "reverb", "spring"];

    private (Features F, Loss Loss) Evaluate(IEnumerable<Block> chain)
    {
        Interlocked.Increment(ref Evaluations);
        var f = Features.Of(Render.Run(chain, di), notes);
        return (f, Loss.Between(target, f));
    }

    private (List<Block> Chain, Loss Loss) Best(IEnumerable<List<Block>> candidates, Func<Loss, double> by)
    {
        var all = candidates.ToList();
        var losses = new Loss[all.Count];
        Parallel.For(0, all.Count, i => losses[i] = Evaluate(all[i]).Loss);
        var best = Enumerable.Range(0, all.Count).MinBy(i => by(losses[i]));
        return (all[best], losses[best]);
    }

    /// <summary>By ear alone.</summary>
    public (List<Block> Chain, Loss Loss) Assemble()
    {
        var front = Gain();
        return Finish(front, []);
    }

    /// <summary>
    /// From a chain that is already about right (the chart's own tone): keep it, correct its spectrum, retune its
    /// modulation, and look for what it lacks (a modulation, a delay, a reverb).
    /// </summary>
    public (List<Block> Chain, Loss Loss) Refine(IReadOnlyList<Block> prior)
    {
        var split = prior.Count;
        while (split > 0 && Times.Contains(prior[split - 1].Type)) split--;
        var front = prior.Take(split).ToList();
        var back = prior.Skip(split).ToList();
        log($"  the chart's tone as it is: {Evaluate(prior).Loss}");
        front = Equalize(front, rounds: 2);
        return Finish(front, back);
    }

    private (List<Block> Chain, Loss Loss) Finish(List<Block> front, List<Block> back)
    {
        front = Modulation(front, back);
        back = Echoes(front, back);
        List<Block> chain = [.. front, .. back];
        return (chain, Evaluate(chain).Loss);
    }

    // ---------------------------------------------------------------- gain: amp, cabinet, EQ, compressor, drive

    private List<Block> Gain()
    {
        // Every amp voice at five gains, each with the EQ that would even out its spectrum. The dynamics tell them apart.
        int[] voices = bass ? [6] : [0, 1, 2, 3, 4, 5];
        float[] gains = [1.5f, 3.5f, 5.5f, 7.5f, 9.5f];
        var tried = new List<(List<Block> Chain, double Score, Features F)>();
        var grid = voices.SelectMany(v => gains.Select(g => (v, g))).ToList();
        var results = new (List<Block>, double, Features)[grid.Count];
        Parallel.For(0, grid.Count, i => results[i] = Front(grid[i].v, grid[i].g));
        var (chain, score, features) = results.MinBy(r => r.Item2);
        foreach (var voice in voices)
        {
            var best = results.Where(r => (int)r.Item1[0].Get("voice") == voice).MinBy(r => r.Item2);
            log($"  amp {Voice(voice),-9} best at gain {best.Item1[0].Get("gain"):0.0}: {best.Item2:0.00}");
        }
        // Finer around the best gain.
        var gain = chain[0].Get("gain");
        foreach (var step in new[] { 1f, 0.5f })
        {
            var around = new[] { gain - step, gain + step }.Where(g => g is >= 0 and <= 10).Select(g => Front((int)chain[0].Get("voice"), g)).ToList();
            foreach (var r in around)
                if (r.Item2 < score) (chain, score, features, gain) = (r.Item1, r.Item2, r.Item3, r.Item1[0].Get("gain"));
        }
        log($"  → {chain[0]}, {chain[1]}");

        // A drive pedal in front, when even the amp's full gain fades faster than the target.
        if (!bass && gain >= 9 && target.LevelSlope > features.LevelSlope + 1.5)
        {
            var with = Best(new[] { 12f, 24f }.Select(d => (List<Block>)[Block.Of("overdrive", ("drive", d), ("tone", 60)), .. chain]), l => l.Dynamics);
            if (with.Loss.Dynamics < Loss.Between(target, features).Dynamics - 0.15) { chain = with.Chain; log($"  + {chain[0]}"); }
        }
        // A compressor, when the target's notes hold their level longer but get duller just as fast.
        var now = Evaluate(chain);
        if (target.LevelSlope > now.F.LevelSlope + 1.5)
        {
            var with = Best(new[] { -22f, -30f, -38f }.Select(t =>
                (List<Block>)[Block.Of("compressor", ("threshold", t), ("ratio", 4), ("makeup", -t * 0.3f)), .. chain]), l => l.Dynamics);
            if (with.Loss.Dynamics < now.Loss.Dynamics - 0.15) { chain = with.Chain; log($"  + {chain[0]}"); }
        }
        return Equalize(chain, rounds: 3);
    }

    private static string Voice(int voice) => new[] { "Clean", "Tweed", "Chime", "Crunch", "Lead", "High gain", "Bass" }[voice];

    /// <summary>An amp voice at a gain into the cabinet that goes with it, scored by its dynamics and by how much EQ it would need.</summary>
    private (List<Block> Chain, double Score, Features F) Front(int voice, float gain)
    {
        var cabinet = voice switch { 0 or 2 => 1, 1 => 0, 3 => 2, 6 => 4, _ => 3 };
        List<Block> chain = [Block.Of("ampsim", ("voice", voice), ("gain", gain)), Block.Of("cabsim", ("type", cabinet))];
        var (f, loss) = Evaluate(chain);
        var eq = SolveEq(f);
        double residual = 0, size = 0;
        var n = 0;
        for (var b = 0; b < Features.Bands; b++)
        {
            if (double.IsNaN(target.Envelope[b]) || double.IsNaN(f.Envelope[b])) continue;
            var d = target.Envelope[b] - f.Envelope[b] - EqAt(eq, Features.BandHz(b));
            residual += d * d;
            n++;
        }
        foreach (var g in eq) size += g * g;
        // The spectrum the EQ can't reach, a fifth of the EQ itself (the voice that needs least is the likeliest), the dynamics.
        var score = Math.Sqrt(residual / Math.Max(1, n)) + 0.2 * Math.Sqrt(size / eq.Length) + 1.5 * loss.Dynamics;
        return (chain, score, f);
    }

    /// <summary>The graphic EQ gains that would bring a candidate's spectrum to the target's: the difference, read at the EQ's bands.</summary>
    private float[] SolveEq(Features candidate)
    {
        var limit = InMix ? 8f : 12f;
        var eq = new float[EqHz.Length];
        double mean = 0;
        var used = 0;
        for (var b = 0; b < Features.Bands; b++)
            if (!double.IsNaN(target.Envelope[b]) && !double.IsNaN(candidate.Envelope[b])) { mean += target.Envelope[b] - candidate.Envelope[b]; used++; }
        mean /= Math.Max(1, used);
        for (var k = 0; k < eq.Length; k++)
        {
            double sum = 0;
            var n = 0;
            for (var b = 0; b < Features.Bands; b++)
            {
                if (Math.Abs(Math.Log2(Features.BandHz(b) / EqHz[k])) > 0.5 || double.IsNaN(target.Envelope[b]) || double.IsNaN(candidate.Envelope[b])) continue;
                sum += target.Envelope[b] - candidate.Envelope[b] - mean;
                n++;
            }
            eq[k] = n > 0 ? Math.Clamp((float)(sum / n), -limit, limit) : 0;
        }
        return eq;
    }

    private static double EqAt(float[] eq, double hz)
    {
        var position = Math.Clamp(Math.Log2(hz / EqHz[0]), 0, eq.Length - 1);
        var k = Math.Min(eq.Length - 2, (int)position);
        return eq[k] + (position - k) * (eq[k + 1] - eq[k]);
    }

    /// <summary>
    /// Puts a graphic EQ at the chain's end (or corrects the one there) so its spectrum meets the target's; a few
    /// rounds, because the bands overlap. Left out when it would do less than 1 dB.
    /// </summary>
    private List<Block> Equalize(List<Block> chain, int rounds)
    {
        var limit = InMix ? 8f : 12f;
        var eq = new float[EqHz.Length];
        var before = Evaluate(chain);
        var best = (Chain: chain, before.Loss);
        for (var round = 0; round < rounds; round++)
        {
            var now = round == 0 ? before : Evaluate(best.Chain);
            var step = SolveEq(now.F);
            for (var k = 0; k < eq.Length; k++) eq[k] = Math.Clamp(eq[k] + (round == 0 ? 1 : 0.7f) * step[k], -limit, limit);
            List<Block> with = [.. chain, Block.Of("graphiceq", [.. EqHz.Select((hz, k) => ($"b{hz:0}", MathF.Round(eq[k], 1)))])];
            var loss = Evaluate(with).Loss;
            if (loss.Envelope < best.Loss.Envelope) best = (with, loss);
        }
        if (best.Chain.Count > chain.Count && before.Loss.Envelope - best.Loss.Envelope < (InMix ? 1.0 : 0.3))
        {
            log($"  EQ: not needed (spectrum {before.Loss.Envelope:0.0} dB off without)");
            return chain;
        }
        if (best.Chain.Count > chain.Count) log($"  EQ: spectrum {before.Loss.Envelope:0.0} → {best.Loss.Envelope:0.0} dB off: {best.Chain[^1]}");
        return best.Chain;
    }

    // ---------------------------------------------------------------- modulation

    private List<Block> Modulation(List<Block> front, List<Block> back)
    {
        var baseline = Evaluate([.. front, .. back]);
        var existing = front.FindIndex(b => Modulations.Contains(b.Type));
        if (existing >= 0)
        {
            // The chart names one: its rate is worth checking against the recording.
            var block = front[existing];
            var tuned = Best(new[] { 0.6f, 0.75f, 0.87f, 1.15f, 1.33f, 1.6f }.Select(m => Replace(front, existing, block.With("rate", Limit(block.Type, "rate", block.Get("rate") * m))).Concat(back).ToList()),
                l => l.Modulation);
            if (tuned.Loss.Modulation < baseline.Loss.Modulation - 0.2)
            {
                log($"  {block.Type}: rate {block.Get("rate"):0.00} → {tuned.Chain[existing].Get("rate"):0.00} Hz (modulation {baseline.Loss.Modulation:0.00} → {tuned.Loss.Modulation:0.00})");
                return tuned.Chain.Take(front.Count).ToList();
            }
            return front;
        }

        // Where does the target wobble more than the chain so far? The strongest excess over the rates.
        var peak = -1;
        double excess = 0;
        for (var j = 0; j < Features.Rates; j++)
        {
            var am = target.AmHarmonics[j] - baseline.F.AmHarmonics[j];
            var fm = (target.Fm[j] - baseline.F.Fm[j]) / 3;
            var e = Math.Max(double.IsNaN(am) ? 0 : am, double.IsNaN(fm) ? 0 : fm);
            if (e > excess) (peak, excess) = (j, e);
        }
        if (target.LongNotes < 3) { log("  modulation: no held notes to hear it on"); return front; }
        if (peak < 0 || excess < 0.8) { log($"  modulation: none (held notes wobble {Math.Max(excess, 0):0.0} dB more than the chain's)"); return front; }
        var rate = (float)Features.RateHz(peak);
        log($"  modulation: held notes wobble {excess:0.0} dB more than the chain's at about {rate:0.0} Hz");

        // Every kind at that rate, a little under and over it (the rates measured are a sixth apart), and at half of it
        // (a phaser's notch passes a harmonic twice per turn).
        var candidates = new List<List<Block>>();
        foreach (var r in new[] { rate * 0.92f, rate, rate * 1.09f, rate / 2 })
        {
            void Add(string type, params (string, float)[] values)
            {
                if (r < 0.3f) return;
                candidates.Add([.. front, Block.Of(type, [("rate", Limit(type, "rate", r)), .. values]), .. back]);
            }
            foreach (var depth in new[] { 35f, 70f }) Add("tremolo", ("depth", depth));
            foreach (var depth in new[] { 50f, 85f })
                foreach (var mix in new[] { 60f, 100f }) Add("rotary", ("depth", depth), ("mix", mix));
            foreach (var depth in new[] { 2f, 4.5f })
                foreach (var mix in new[] { 25f, 50f }) Add("chorus", ("depth", depth), ("mix", mix));
            foreach (var feedback in new[] { 20f, 60f }) Add("phaser", ("feedback", feedback));
            foreach (var mix in new[] { 25f, 50f }) Add("flanger", ("mix", mix));
            foreach (var depth in new[] { 50f, 90f }) Add("vibe", ("depth", depth));
        }
        double By(Loss l) => l.Modulation + 0.3 * l.Envelope;
        var best = Best(candidates, By);
        if (By(best.Loss) > By(baseline.Loss) - 0.3) { log("  modulation: no effect explains it"); return front; }
        var at = front.Count;
        // Refine the rate, then the depth.
        var found = best.Chain[at];
        var finer = Best(new[] { 0.8f, 0.9f, 1.1f, 1.25f }.Select(m => Replace(best.Chain, at, found.With("rate", Limit(found.Type, "rate", found.Get("rate") * m)))), By);
        if (By(finer.Loss) < By(best.Loss)) best = finer;
        found = best.Chain[at];
        var knob = found.Type is "phaser" or "flanger" ? "mix" : "depth";
        finer = Best(new[] { 0.7f, 1.3f }.Select(m => Replace(best.Chain, at, found.With(knob, Limit(found.Type, knob, found.Get(knob) * m)))), By);
        if (By(finer.Loss) < By(best.Loss)) best = finer;
        log($"  + {best.Chain[at]} (modulation {baseline.Loss.Modulation:0.00} → {best.Loss.Modulation:0.00})");
        return best.Chain.Take(front.Count + 1).ToList();
    }

    private static List<Block> Replace(List<Block> chain, int at, Block block)
    {
        var copy = new List<Block>(chain);
        copy[at] = block;
        return copy;
    }

    private static float Limit(string type, string id, float value)
    {
        var info = RiffRind.Dsp.Effects.EffectCatalog.Find(type)!;
        return info.Params[info.IndexOf(id)].Clamp(value);
    }

    // ---------------------------------------------------------------- delay and reverb

    private List<Block> Echoes(List<Block> front, List<Block> back)
    {
        var baseline = Evaluate([.. front, .. back]);

        if (Environment.GetEnvironmentVariable("S7_DEBUG") is not null)
            for (var i = 0; i < Features.Lags; i += 2) log($"    {1000 * Features.LagSeconds(i),5:0} ms: target {target.Echo[i],6:0.0} {target.Repeats[i],6:0.0}  chain {baseline.F.Echo[i],6:0.0} {baseline.F.Repeats[i],6:0.0}");
        if (!back.Exists(b => b.Type is "delay" or "tape"))
        {
            // A delay plays every attack again: where do the target's onsets follow the chain's, later?
            var echoes = Features.EchoCorrelation(target.Onsets, baseline.F.Onsets);
            if (Environment.GetEnvironmentVariable("S7_DEBUG") is not null)
                log("    onsets again: " + string.Join(" ", echoes.Select((v, i) => $"{1000 * Features.LagSeconds(i):0}:{v:0.00}").Where((_, i) => i % 2 == 0)));
            var peak = Enumerable.Range(2, Features.Lags - 3).MaxBy(i => echoes[i]);
            var sorted = echoes.Skip(2).Order().ToList();
            var median = sorted[sorted.Count / 2];
            var spread = 1.4826 * sorted.Select(v => Math.Abs(v - median)).Order().ElementAt(sorted.Count / 2);
            if (echoes[peak] > 0.12 && echoes[peak] - median > 4 * spread)
            {
                // Its top, between the 10 ms steps.
                double y0 = echoes[peak - 1], y1 = echoes[peak], y2 = echoes[Math.Min(peak + 1, Features.Lags - 1)];
                var offset = y0 - 2 * y1 + y2 < 0 ? 0.5 * (y0 - y2) / (y0 - 2 * y1 + y2) : 0;
                var time = (float)(1000 * (Features.LagSeconds(peak) + 0.01 * Math.Clamp(offset, -0.5, 0.5)));
                log($"  delay: the attacks come again {time:0} ms later (correlation {echoes[peak]:0.00}, elsewhere {median:0.00} ± {spread:0.00})");
                var candidates = new List<List<Block>>();
                foreach (var type in new[] { "delay", "tape" })
                {
                    foreach (var feedback in new[] { 15f, 40f })
                    {
                        foreach (var mix in new[] { 12f, 25f, 45f })
                            candidates.Add([.. front, Block.Of(type, ("time", time), ("feedback", feedback), ("mix", mix)), .. back]);
                    }
                }
                // The right one leaves nothing of it: neither too little echo there (a peak) nor too much (a dip).
                double Left(Features f)
                {
                    var c = Features.EchoCorrelation(target.Onsets, f.Onsets);
                    return Enumerable.Range(Math.Max(0, peak - 2), 5).Where(i => i < Features.Lags).Max(i => Math.Abs(c[i] - median));
                }
                var results = new (Features F, Loss Loss)[candidates.Count];
                Parallel.For(0, candidates.Count, i => results[i] = Evaluate(candidates[i]));
                var best = Enumerable.Range(0, candidates.Count).MinBy(i => Left(results[i].F) + 0.02 * results[i].Loss.Repeats);
                var before = Left(baseline.F);
                if (Left(results[best].F) < 0.5 * before)
                {
                    log($"  + {candidates[best][front.Count]} (correlation there {before:0.00} → {Left(results[best].F):0.00})");
                    back = candidates[best].Skip(front.Count).ToList();
                    baseline = results[best];
                }
                else
                {
                    log($"  delay: none explains it ({before:0.00} → {Left(results[best].F):0.00} at best)");
                }
            }
            else
            {
                log($"  delay: none (the attacks come again with {Math.Max(0, echoes[peak]):0.00} at most, elsewhere {median:0.00} ± {spread:0.00})");
            }
        }
        if (InMix)
        {
            log("  reverb: not judged in a mix (the band fills the silence after a note)");
        }
        else if (!back.Exists(b => b.Type is "reverb" or "spring"))
        {
            // A reverb lifts everything that is left of a note; the spring goes with the cleaner amps.
            var candidates = new List<List<Block>>();
            foreach (var mix in new[] { 12f, 25f, 40f })
            {
                foreach (var decay in new[] { 1.5f, 3f }) candidates.Add([.. front, .. back, Block.Of("spring", ("decay", decay), ("mix", mix))]);
                foreach (var decay in new[] { 1f, 2f, 4f }) candidates.Add([.. front, .. back, Block.Of("reverb", ("decay", decay), ("mix", mix))]);
            }
            double By(Loss l) => l.Echo + l.Repeats;
            var best = Best(candidates, By);
            if (target.EchoNotes < 3)
            {
                log("  reverb: no stopped notes to hear it after");
            }
            else if (best.Loss.Echo < baseline.Loss.Echo - 1 && By(best.Loss) < By(baseline.Loss) * 0.8)
            {
                log($"  + {best.Chain[^1]} (tail {baseline.Loss.Echo:0.0} → {best.Loss.Echo:0.0} dB off)");
                back = best.Chain.Skip(front.Count).ToList();
                baseline = Evaluate([.. front, .. back]);
            }
            else
            {
                log("  reverb: none");
            }
        }
        return back;
    }
}
