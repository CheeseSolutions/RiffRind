using RiffRind.Analysis.Guitar;
using RiffRind.Formats.Wav;
using RiffRind.Play.Takes;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.AppCore;

/// <summary>
/// The player's DI recorded during a lesson try (docs/learn.md §6): played back next to the example through the same
/// tone, and its techniques measured (<see cref="TechniqueMeter"/>). Chart time maps into the recording through the
/// detection's anchors (a wait-mode try stops between notes; the anchors follow).
/// </summary>
public sealed class LessonTake
{
    private readonly (double Chart, long Sample)[] _anchors;

    private LessonTake(float[] samples, int rate, (double Chart, long Sample)[] anchors)
    {
        Samples = samples;
        Rate = rate;
        _anchors = anchors;
    }

    public float[] Samples { get; }
    public int Rate { get; }
    public TechniqueReport? Report { get; private set; }

    /// <summary>The take at <paramref name="wav"/> with its sidecar; null when either is missing or holds nothing.</summary>
    public static LessonTake? Load(string wav)
    {
        try
        {
            var sidecar = TakeSidecar.Read(TakeSidecar.PathFor(wav));
            var (samples, rate) = WavFile.ReadMono(wav);
            if (samples.Length == 0 || sidecar.Anchors.Count == 0) return null;
            return new LessonTake(samples, rate, [.. sidecar.Anchors.OrderBy(a => a.Chart)]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Seconds into the recording where chart time <paramref name="chart"/> was heard (between anchors linearly, past them at speed 1).</summary>
    public double At(double chart)
    {
        var a = _anchors;
        if (a.Length == 1 || chart <= a[0].Chart) return a[0].Sample / (double)Rate + (chart - a[0].Chart);
        for (var i = 1; i < a.Length; i++)
        {
            if (chart <= a[i].Chart)
            {
                var span = a[i].Chart - a[i - 1].Chart;
                var u = span <= 1e-9 ? 1 : (chart - a[i - 1].Chart) / span;
                return (a[i - 1].Sample + u * (a[i].Sample - a[i - 1].Sample)) / Rate;
            }
        }

        return a[^1].Sample / (double)Rate + (chart - a[^1].Chart);
    }

    /// <summary>The take from just before <paramref name="from"/> to <paramref name="to"/> (chart time), for listening.</summary>
    public float[] Stretch(double from, double to)
    {
        var a = Math.Clamp((int)((At(from) - 0.3) * Rate), 0, Samples.Length);
        var b = Math.Clamp((int)((At(to) + 0.5) * Rate), a, Samples.Length);
        return Samples[a..b];
    }

    /// <summary>Measures the techniques <paramref name="track"/>'s notes ask for (in the background: a second or so).</summary>
    public TechniqueReport Measure(GuitarPart track)
    {
        var notes = track.Notes;
        var metered = new List<MeteredNote>();
        for (var i = 0; i < notes.Count; i++)
        {
            var n = notes[i];
            if (n.Chord >= 0 || n.Has(Technique.Mute) && !n.Has(Technique.PalmMute)) continue;
            // The note lasts to its end, or to the next attack anywhere (a new pick changes the sound).
            var next = double.MaxValue;
            for (var j = i + 1; j < notes.Count; j++)
                if (notes[j].Time > n.Time + 1e-3) { next = notes[j].Time; break; }
            var end = Math.Min(n.Time + Math.Max(n.Sustain, 0.4), next);
            var fretted = track.Pitch(n) + track.CentOffset / 100;
            Metered? kind = n.MaxBend > 0 && n.Bend is { Length: > 0 } ? Metered.Bend
                : n.Has(Technique.Tremolo) ? Metered.Tremolo
                : n.Has(Technique.Vibrato) ? Metered.Vibrato
                : n.Has(Technique.PinchHarmonic) ? Metered.PinchHarmonic
                : n.Has(Technique.PalmMute) ? Metered.PalmMute
                : n.Has(Technique.Harmonic) || n.Has(Technique.HammerOn) || n.Has(Technique.PullOff) ? null
                : Metered.Open;
            if (kind is not { } k) continue;
            // A bend's target is its highest point; a pre-bend released isn't measured as a bend.
            var target = k == Metered.Bend ? fretted + n.MaxBend : fretted;
            if (k == Metered.Bend && n.Bend![0].Semitones >= n.MaxBend - 0.01) continue;
            metered.Add(new MeteredNote(k, At(n.Time), At(end), fretted, target));
        }
        return Report = TechniqueMeter.Measure(Samples, Rate, metered);
    }
}
