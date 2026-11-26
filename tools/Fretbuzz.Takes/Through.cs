using Fretbuzz.Dsp.Effects;
using Fretbuzz.Formats.Nam;
using Fretbuzz.Formats.Wav;

/// <summary>
/// A chain of the built-in effects run offline over a whole signal, so a real take and the synthesized guitar can be
/// heard and measured through the same gain: "fuzz" (fuzz into a 4x12 IR), "lead" (overdrive into a NAM amp capture
/// and the IR), "crunch" (the amp alone, into the IR). Models and IRs come from ~/.config/fretbuzz/models and irs.
/// </summary>
static unsafe class Through
{
    public static float[] Run(string chain, float[] input, int rate)
    {
        var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "fretbuzz");
        var effects = new List<Effect>();
        Effect Drive(DriveKind kind, float drive, float tone)
        {
            var d = new Drive(kind);
            d.SetParam(0, drive);
            d.SetParam(1, tone);
            return d;
        }
        Effect Amp()
        {
            var file = Directory.GetFiles(Path.Combine(config, "models"), "*.nam").OrderBy(f => f).First(f => f.Contains("JCM2000") || true);
            file = Directory.GetFiles(Path.Combine(config, "models"), "*JCM2000*.nam").FirstOrDefault() ?? file;
            var amp = new Amp();
            amp.SetResource(Fretbuzz.Dsp.Effects.Amp.Prepare(NamFile.Load(file)), file, live: false);
            return amp;
        }
        Effect Cab()
        {
            var file = Directory.GetFiles(Path.Combine(config, "irs"), "*.wav").OrderBy(f => f).First();
            using var reader = new WavReader(File.OpenRead(file));
            var all = new List<float>();
            var buffer = new float[4096 * reader.Channels];
            int n;
            while ((n = reader.Read(buffer)) > 0)
                for (var i = 0; i < n; i++) all.Add(buffer[i * reader.Channels]);
            var cab = new Cab();
            cab.SetResource(Fretbuzz.Dsp.Effects.Cab.Prepare([.. all], reader.SampleRate, rate), file, live: false);
            return cab;
        }
        switch (chain)
        {
            case "fuzz": effects.Add(Drive(DriveKind.Fuzz, 36, 50)); effects.Add(Cab()); break;
            case "lead": effects.Add(Drive(DriveKind.Overdrive, 18, 60)); effects.Add(Amp()); effects.Add(Cab()); break;
            case "crunch": effects.Add(Amp()); effects.Add(Cab()); break;
            default: throw new ArgumentException($"unknown chain {chain} (fuzz, lead, crunch)");
        }
        var output = (float[])input.Clone();
        const int block = 256;
        var dryL = new float[block];
        var dryR = new float[block];
        foreach (var e in effects)
        {
            e.SetSampleRate(rate);
            e.SnapParams();
            e.Reset();
        }
        fixed (float* x = output)
        fixed (float* dl = dryL)
        fixed (float* dr = dryR)
            for (var i = 0; i < output.Length; i += block)
            {
                var frames = Math.Min(block, output.Length - i);
                foreach (var e in effects) e.Run(x + i, null, frames, dl, dr);
            }
        foreach (var e in effects) e.Dispose();
        return output;
    }

    public static void Write(string path, float[] x, int rate)
    {
        if (File.Exists(path)) File.Delete(path);
        using var w = new WavWriter(path, 1, rate);
        w.Write(x);
    }
}
