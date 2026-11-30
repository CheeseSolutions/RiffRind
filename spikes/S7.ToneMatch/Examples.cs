using Fretbuzz.Songs.Guitar;
using Fretbuzz.Synth;
using System.Text.Json;
using Fretbuzz.Formats.Wav;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using static Common;

/// <summary>
/// Chains we know, hidden from the matcher, at rising complexity. The target is a guitar the matcher doesn't have:
/// the synthesized part with other timing and force and a brighter pickup (or a real DI take), through the hidden
/// chain; the matcher gets the target's sound, the chart, and its own synthesized part. Some targets are buried in
/// another song's recording, to see what a mix does.
/// </summary>
static class Examples
{
    private sealed record Example(string Name, string Song, string Track, Block[] Hidden, bool Mix = false, string? Tone = null)
    {
        public bool HasDelay => Hidden.Any(b => b.Type is "delay" or "tape");
    }

    public static void Run(IReadOnlyList<ISongFormat> formats, string songs, string folder)
    {
        string File(string pattern) => Directory.GetFiles(songs, pattern).FirstOrDefault() ?? throw new FileNotFoundException($"no {pattern} in {songs}");
        var arpeggio = File("creep_p.psarc");
        var riff = File("*Hurricane*.psarc");
        Block[] clean = [Block.Of("ampsim", ("voice", 0), ("gain", 3.5f)), Block.Of("cabsim", ("type", 1))];
        Block[] blackHole =
        [
            Block.Of("compressor", ("threshold", -28), ("ratio", 4), ("makeup", 6)), Block.Of("ampsim", ("voice", 0), ("gain", 4)), Block.Of("cabsim", ("type", 1)),
            Block.Of("rotary", ("rate", 6.2f), ("depth", 75)), Block.Of("tape", ("time", 430), ("feedback", 35), ("wobble", 60), ("mix", 35)),
        ];
        Block[] leadDelay =
        [
            Block.Of("overdrive", ("drive", 14), ("tone", 60)), Block.Of("ampsim", ("voice", 4), ("gain", 6.5f)), Block.Of("cabsim", ("type", 3)),
            Block.Of("delay", ("time", 380), ("feedback", 35), ("mix", 30)), Block.Of("reverb", ("decay", 2), ("mix", 20)),
        ];
        Example[] examples =
        [
            new("1 clean amp, spring reverb", arpeggio, "Lead", [.. clean, Block.Of("spring", ("decay", 2.5f), ("mix", 30))]),
            new("2 crunch amp", riff, "Rhythm", [Block.Of("ampsim", ("voice", 3), ("gain", 6), ("bass", 6), ("treble", 6.5f)), Block.Of("cabsim", ("type", 2)), Block.Of("reverb", ("decay", 1.2f), ("mix", 12))]),
            new("3 tremolo", arpeggio, "Lead", [Block.Of("ampsim", ("voice", 1), ("gain", 3.5f)), Block.Of("cabsim", ("type", 0)), Block.Of("tremolo", ("rate", 5.2f), ("depth", 65)), Block.Of("spring", ("mix", 20))]),
            new("4 chorus, delay, reverb", arpeggio, "Lead", [Block.Of("compressor", ("threshold", -26), ("makeup", 5)), .. clean, Block.Of("chorus", ("rate", 0.9f), ("depth", 4), ("mix", 50)),
                Block.Of("delay", ("time", 450), ("feedback", 30), ("mix", 30)), Block.Of("reverb", ("decay", 2.5f), ("mix", 25))]),
            new("5 high gain, scooped", riff, "Rhythm", [Block.Of("ampsim", ("voice", 5), ("gain", 7.5f)), Block.Of("cabsim", ("type", 3)), Block.Of("graphiceq", ("b100", 4), ("b800", -6), ("b3200", 4))]),
            new("6 lead: overdrive, amp, delay, reverb", riff, "Lead", leadDelay),
            new("7 rotary into tape echo (Black Hole Sun's intro)", arpeggio, "Lead", blackHole),
            new("8 the same in a mix", arpeggio, "Lead", blackHole, Mix: true),
            new("9 lead in a mix", riff, "Lead", leadDelay, Mix: true),
        ];

        var summary = new StringWriter();
        summary.WriteLine($"{"example",-48} {"gain",-16} {"modulation",-26} {"delay",-18} {"reverb",-8} spectrum  blocks");
        (float[] L, float[]? R)? backing = null;
        foreach (var example in examples)
        {
            if (Environment.GetEnvironmentVariable("S7_ONLY") is { } only && !only.Split(',').Contains(example.Name[..1])) continue;
            var song = formats.OpenAsPlayed(example.Song);
            var track = song.GuitarParts().First(t => t.Name.Contains(example.Track, StringComparison.OrdinalIgnoreCase));
            var (from, to) = Passage(track, example.Tone, 14, shortNotes: example.HasDelay);
            var report = new StringWriter();
            void Say(string line) { Console.WriteLine(line); report.WriteLine(line); }
            Say($"== {example.Name}: {song.Info.Title} / {track.Name}, {from:0}-{to:0} s");
            var notes = Features.Score(track, from, to);

            // The target's guitar: other timing and force, a brighter pickup.
            var other = Render.Run([Block.Of("eq", ("highfreq", 2500), ("highgain", 5), ("midfreq", 500), ("midgain", -3))], PartSynth.Render(track, from, to, Render.Rate, seed: 7)).L;
            var hidden = Render.Run(example.Hidden, other);
            var target = hidden;
            if (example.Mix)
            {
                // Another song's recording under it, as loud as the guitar.
                backing ??= Audio(formats.OpenAsPlayed(File("u2with_p.psarc")), 60, 60 + 16);
                var gain = (float)Math.Pow(10, (Render.RmsDb(hidden.L) - Render.RmsDb(backing.Value.L)) / 20);
                target = ([.. hidden.L.Select((v, i) => v + gain * backing.Value.L[i])], [.. (hidden.R ?? hidden.L).Select((v, i) => v + gain * (backing.Value.R ?? backing.Value.L)[i])]);
            }
            var di = PartSynth.Render(track, from, to, Render.Rate);
            var features = Features.Of(target, notes);
            Say($"  {notes.Count} notes, {features.LongNotes} held, {features.EchoNotes} stopped by the next on their string");
            var matcher = new Matcher(di, notes, features, track.Role == PartRole.Bass, Say) { InMix = example.Mix };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (chain, loss) = matcher.Assemble();
            Say($"  hidden:\n{Describe(example.Hidden)}\n  found ({matcher.Evaluations} chains tried in {watch.Elapsed.TotalSeconds:0} s):\n{Describe(chain)}\n    distance {loss}");
            var row = Compare(example.Hidden, chain, loss);
            Say($"  {row}");
            summary.WriteLine($"{example.Name,-48} {row}");

            var path = Path.Combine(folder, "examples", example.Name);
            if (example.Mix) Write(Path.Combine(path, "target (in the mix).wav"), target);
            Write(Path.Combine(path, "target.wav"), hidden);
            Write(Path.Combine(path, "matched.wav"), Render.Run(chain, di));
            Write(Path.Combine(path, "matched, on the target's guitar.wav"), Render.Run(chain, other));
            Write(Path.Combine(path, "dry guitar.wav"), di);
            WriteTone(Path.Combine(path, "matched.json"), $"S7 {example.Name}", chain);
            System.IO.File.WriteAllText(Path.Combine(path, "report.txt"), report.ToString());
            Console.WriteLine();
        }
        Console.WriteLine(summary);
        System.IO.File.WriteAllText(Path.Combine(folder, "examples", "summary.txt"), summary.ToString());
        Console.WriteLine($"→ {Path.Combine(folder, "examples")}");
    }

    /// <summary>One line: what the found chain got right of the hidden one.</summary>
    private static string Compare(IReadOnlyList<Block> hidden, IReadOnlyList<Block> found, Loss loss)
    {
        string[] modulations = ["chorus", "flanger", "phaser", "vibe", "tremolo", "rotary"];
        Block? Of(IReadOnlyList<Block> chain, params string[] types) => chain.FirstOrDefault(b => types.Contains(b.Type));
        string Pair(Block? h, Block? f, string knob, string unit)
        {
            if (h is null && f is null) return "-";
            if (h is null) return $"extra {f!.Type}";
            if (f is null) return $"MISSED {h.Type}";
            var same = h.Type == f.Type || (h.Type is "delay" or "tape" && f.Type is "delay" or "tape");
            // Right kind and within 15 % of the hidden value: ok. Right kind, wrong value: "off".
            var near = Math.Abs(f.Get(knob) / h.Get(knob) - 1) <= 0.15;
            var format = unit == "ms" ? "0" : "0.#";
            return $"{(same ? near ? "ok" : "off" : $"{f.Type} for {h.Type}")} {h.Get(knob).ToString(format)}→{f.Get(knob).ToString(format)} {unit}";
        }
        var gain = $"{Saturation(hidden):0}→{Saturation(found):0} % THD";
        var reverb = (Of(hidden, "reverb", "spring"), Of(found, "reverb", "spring")) switch { (null, null) => "-", (null, _) => "extra", (_, null) => "MISSED", _ => "ok" };
        return $"{gain,-16} {Pair(Of(hidden, modulations), Of(found, modulations), "rate", "Hz"),-26} {Pair(Of(hidden, "delay", "tape"), Of(found, "delay", "tape"), "time", "ms"),-18} {reverb,-8} {loss.Envelope,4:0.0} dB   {hidden.Count}→{found.Count}";
    }

    /// <summary>How much a chain's drives and amp distort a guitar-level 220 Hz tone (THD, %): the gain of a chain as one number.</summary>
    private static double Saturation(IReadOnlyList<Block> chain)
    {
        var x = new float[Render.Rate];
        for (var i = 0; i < x.Length; i++) x[i] = 0.1f * MathF.Sin(2 * MathF.PI * 220 * i / Render.Rate);
        var y = Render.Run(chain.Where(b => b.Type is "boost" or "overdrive" or "distortion" or "fuzz" or "ampsim"), x).L;
        double Amplitude(double hz)
        {
            double c = 0, s = 0;
            for (var i = Render.Rate / 2; i < y.Length; i++) { c += y[i] * Math.Cos(2 * Math.PI * hz * i / Render.Rate); s += y[i] * Math.Sin(2 * Math.PI * hz * i / Render.Rate); }
            return Math.Sqrt(c * c + s * s);
        }
        double harmonics = 0;
        for (var h = 2; h <= 10; h++) harmonics += Math.Pow(Amplitude(220 * h), 2);
        return 100 * Math.Sqrt(harmonics) / Math.Max(Amplitude(220), 1e-12);
    }
}
