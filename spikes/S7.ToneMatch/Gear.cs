using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

/// <summary>How the library's Rocksmith tones translate: how many songs carry descriptions, which effects they come out as.</summary>
static class Gear
{
    public static void Run(IReadOnlyList<ISongFormat> formats, string folder)
    {
        int files = 0, described = 0, tones = 0, blocks = 0, failed = 0, invalid = 0;
        var types = new Dictionary<string, int>();
        var lengths = new List<int>();
        var gate = new object();
        Parallel.ForEach(Directory.GetFiles(folder, "*.psarc"), file =>
        {
            Song song;
            try { song = formats.OpenAsPlayed(file); }
            catch (Exception) { Interlocked.Increment(ref failed); return; }
            lock (gate)
            {
                files++;
                if (song.Tracks.Any(t => t.ToneDefinitions.Count > 0)) described++;
                foreach (var tone in song.Tracks.SelectMany(t => t.ToneDefinitions))
                {
                    tones++;
                    lengths.Add(tone.Blocks.Count);
                    foreach (var b in tone.Blocks)
                    {
                        blocks++;
                        types[b.Type] = types.GetValueOrDefault(b.Type) + 1;
                        // Every block must be one the catalog can build, every value inside its parameter's range.
                        var info = Fretbuzz.Dsp.Effects.EffectCatalog.Find(b.Type);
                        if (info is null || b.Params.Any(p => info.IndexOf(p.Key) < 0 || p.Value < info.Params[info.IndexOf(p.Key)].Min || p.Value > info.Params[info.IndexOf(p.Key)].Max))
                        {
                            if (invalid++ < 10) Console.WriteLine($"  invalid: {b.Type} from {b.Source}: {string.Join(", ", b.Params.Select(p => $"{p.Key}={p.Value}"))}");
                        }
                    }
                }
            }
        });
        lengths.Sort();
        Console.WriteLine($"{files} songs ({failed} unreadable), {described} with described tones; {tones} tones, {blocks} blocks");
        Console.WriteLine($"blocks the catalog can't build or with values out of range: {invalid}");
        Console.WriteLine($"blocks per tone: median {lengths[lengths.Count / 2]}, 90 % up to {lengths[lengths.Count * 9 / 10]}, most {lengths[^1]}");
        foreach (var (type, n) in types.OrderByDescending(t => t.Value)) Console.WriteLine($"  {n,6}  {type}");
    }
}
