using Fretbuzz.Analysis.Detection;
using Fretbuzz.Songs.Library;

internal static class OnsetsMode
{
    public static readonly Mode Mode = new("--onsets", """
        --onsets [take.json or takes folder] [--flux <a> <b>]
            The charted groups of an aligned take (the first of a folder) beside the attacks the onset tracker heard
            (chart time, ms from the nearest group), to see whether every pluck of a quick passage was heard at all.
            --flux  instead of the list of onsets: the raw log spectral flux and level every 5 ms between chart seconds a and b
        """, [new("--onsets"), new("--flux", 2)], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var files = Take.Files(command);
        if (files.Length == 0) return;
        var take = Take.Load(files[0], formats);
        if (take is null) return;
        var heard = new List<long>();
        var tracker = new OnsetTracker(take.Rate);
        for (var i = 0; i < take.Audio.Length; i += 512) tracker.Push(take.Audio.AsSpan(i, Math.Min(512, take.Audio.Length - i)), heard.Add);
        double ChartTime(long sample)
        {
            var a = take.Anchors[0];
            foreach (var x in take.Anchors)
                if (x.Sample <= sample) a = x;
            return a.Chart + (sample - a.Sample) / (double)take.Rate;
        }
        var times = heard.Select(ChartTime).ToArray();
        foreach (var group in take.Chart.Groups.Where(g => g.Time >= take.From && g.Time <= take.To))
        {
            var near = times.Where(t => Math.Abs(t - group.Time) <= 0.1).Select(t => $"{(t - group.Time) * 1000:+0;-0}").ToArray();
            Console.WriteLine($"  #{Array.IndexOf(take.Chart.Groups, group),-4} {group.Time,7:0.000}  {string.Join(" ", group.Midis.Select(m => Fretbuzz.Music.Notes.Name(m))),-16} heard {(near.Length == 0 ? "-" : string.Join(",", near))} ms");
        }
        // --flux a b: the raw log spectral flux and level every 5 ms between chart seconds a and b.
        if (command.Has("--flux"))
        {
            double a = command.Numbers("--flux")[0], b = command.Numbers("--flux")[1];
            const int n = 1024, hop = 240;
            var fft = new Fretbuzz.Dsp.Spectral.Fft<double>(n);
            var re = new double[n]; var im = new double[n]; var prev = new double[n / 2];
            for (var s = take.SampleAt(a) - hop; s < take.SampleAt(b); s += hop)
            {
                Array.Clear(im);
                double sq = 0;
                for (var k = 0; k < n; k++) { var v = s + k < take.Audio.Length ? take.Audio[s + k] : 0; sq += v * v; re[k] = v * (0.5 - 0.5 * Math.Cos(2 * Math.PI * k / (n - 1))); }
                fft.Forward(re, im);
                double flux = 0;
                for (var k = 2; k < n / 2; k++) { var m = Math.Log(1 + 100 * Math.Sqrt(re[k] * re[k] + im[k] * im[k])); flux += Math.Max(0, m - prev[k]); prev[k] = m; }
                var t = ChartTime(s);
                if (t >= a) Console.WriteLine($"  {t,7:0.000} level {10 * Math.Log10(sq / n + 1e-14),6:0.0} flux {flux,6:0} {new string('#', (int)Math.Min(80, flux / 4))}");
            }
            return;
        }
        Console.WriteLine($"  onsets heard: {string.Join(" ", times.Where(t => t >= take.From && t <= take.To).Select(t => t.ToString("0.00")))}");
    }
}
