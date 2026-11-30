using Fretbuzz.Dsp.Spectral;
using Fretbuzz.Music;

namespace Fretbuzz.Analysis;

/// <summary>A chord as guessed from what sounds: the chord, its name ("Am", "D/F♯") and how well the notes found fit it (0 to 1).</summary>
public readonly record struct ChordGuess(ChordSymbol Chord, string Name, double Fit);

/// <summary>
/// A best-effort guess at the chord being strummed (the tuner shows it): the strongest notes are found one after
/// another by harmonic salience (a note is as loud as its harmonics together; each found note's harmonics are taken
/// out before the next is looked for), folded into pitch classes and compared with the common chord shapes. It names
/// what it hears, not what was meant: a muted string or a strong overtone changes the answer. Not for the audio
/// thread; reuses its buffers.
/// </summary>
public sealed class ChordGuesser
{
    /// <summary>Samples looked at: 170 ms at 48 kHz, enough to tell a bass's low notes apart.</summary>
    public const int Size = 8192;
    /// <summary>The notes looked for when nobody says otherwise (MIDI): a bass's low E to a guitar's top frets.</summary>
    public const int DefaultLowest = 28, DefaultHighest = 88;
    private const int Harmonics = 6, MaxNotes = 6;
    private readonly int _lowest, _highest;

    private static readonly IReadOnlyList<ChordQuality> Shapes = ChordQuality.Common;

    private readonly Fft<double> _fft = new(Size);
    private readonly double[] _re = new double[Size], _im = new double[Size], _magnitude = new double[Size / 2], _window = new double[Size];
    private readonly double[] _classes = new double[12];
    private readonly double[] _peakBin = new double[512], _peakLevel = new double[512];
    private int _peakCount;

    /// <param name="lowest">The lowest note the instrument listened to can play (MIDI), and</param>
    /// <param name="highest">its highest.</param>
    public ChordGuesser(int lowest = DefaultLowest, int highest = DefaultHighest)
    {
        (_lowest, _highest) = (lowest, highest);
        for (var i = 0; i < Size; i++) _window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size);
    }

    /// <summary>The notes found by the last <see cref="Guess"/> (MIDI), strongest first.</summary>
    public List<int> Notes { get; } = new(MaxNotes);

    /// <summary>
    /// Guesses the chord in the last <see cref="Size"/> samples of <paramref name="samples"/> (mono). Null when it is
    /// too quiet, when fewer than two different notes sound, or when they fit no chord well.
    /// </summary>
    public ChordGuess? Guess(ReadOnlySpan<float> samples, int sampleRate, double a4 = 440, bool flats = false)
    {
        Notes.Clear();
        if (samples.Length < Size || sampleRate <= 0) return null;
        samples = samples[^Size..];
        double energy = 0;
        for (var i = 0; i < Size; i++)
        {
            energy += samples[i] * samples[i];
            _re[i] = samples[i] * _window[i];
            _im[i] = 0;
        }
        if (Math.Sqrt(energy / Size) < 0.003) return null;
        _fft.Forward(_re, _im);
        // Up to 5 kHz: above that a guitar has nothing that names a note.
        var top = Math.Min(Size / 2, (int)(5000.0 * Size / sampleRate));
        for (var k = 0; k < Size / 2; k++) _magnitude[k] = k < top ? Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]) : 0;
        FindPeaks();

        // The strongest note, its harmonics out, the next one, as long as they are not much weaker than the first.
        Array.Clear(_classes);
        var binHz = (double)sampleRate / Size;
        double first = 0;
        var lowest = int.MaxValue;
        for (var n = 0; n < MaxNotes; n++)
        {
            var best = -1;
            double bestSalience = 0;
            for (var midi = _lowest; midi <= _highest; midi++)
            {
                var salience = Salience(Music.Notes.Frequency(midi, a4) / binHz, cancel: false);
                if (salience > bestSalience) (best, bestSalience) = (midi, salience);
            }
            if (best < 0 || (n > 0 && bestSalience < first * 0.22)) break;
            if (n == 0) first = bestSalience;
            Salience(Music.Notes.Frequency(best, a4) / binHz, cancel: true);
            Notes.Add(best);
            _classes[best % 12] += bestSalience;
            lowest = Math.Min(lowest, best);
        }

        double total = 0;
        var distinct = 0;
        for (var c = 0; c < 12; c++)
        {
            total += _classes[c];
            if (_classes[c] > 0) distinct++;
        }
        if (distinct < 2 || total <= 0) return null;

        // The shape that covers what sounds (precision) with all of its own notes sounding (recall).
        var bass = lowest % 12;
        (double Score, int Root, int Shape) found = (0, -1, -1);
        for (var root = 0; root < 12; root++)
            for (var s = 0; s < Shapes.Count; s++)
            {
                var tones = Shapes[s].Tones;
                double inside = 0;
                var present = 0;
                foreach (var t in tones)
                {
                    var w = _classes[(root + t) % 12];
                    inside += w;
                    if (w > 0) present++;
                }
                if (_classes[root] <= 0) continue; // a chord without its root sounding is another chord
                var score = inside / total * present / tones.Length;
                if (root == bass) score += 0.03;       // the lowest note is the root more often than not
                score -= 0.002 * s;                     // equal fits: the plainer shape
                if (score > found.Score) found = (score, root, s);
            }
        if (found.Root < 0 || found.Score < 0.75) return null;
        // A lowest note that belongs to the chord is its bass ("D/F♯"); one that doesn't was a slip.
        var chord = new ChordSymbol(found.Root, Shapes[found.Shape], Shapes[found.Shape].Has(bass - found.Root) ? bass : found.Root);
        return new ChordGuess(chord, chord.Name(flats), Math.Min(1, found.Score));
    }

    /// <summary>
    /// The spectrum's peaks with their exact place between bins (a parabola through the peak and its neighbours):
    /// at 100 Hz a semitone is one bin wide, so whole bins can't tell neighbouring notes apart.
    /// </summary>
    private void FindPeaks()
    {
        _peakCount = 0;
        double max = 0;
        for (var k = 1; k < _magnitude.Length; k++) max = Math.Max(max, _magnitude[k]);
        for (var k = 2; k < _magnitude.Length - 1 && _peakCount < _peakBin.Length; k++)
        {
            double a = _magnitude[k - 1], b = _magnitude[k], c = _magnitude[k + 1];
            if (b < max * 0.01 || b <= a || b < c) continue;
            var shift = a - 2 * b + c is var curve && curve < 0 ? 0.5 * (a - c) / curve : 0;
            _peakBin[_peakCount] = k + shift;
            _peakLevel[_peakCount++] = b - 0.25 * (a - c) * shift;
        }
    }

    /// <summary>
    /// How strongly a note at <paramref name="bin"/> (fractional) sounds: its harmonics' peaks added up, higher ones
    /// counting less. <paramref name="cancel"/>: takes those peaks out.
    /// </summary>
    private double Salience(double bin, bool cancel)
    {
        double sum = 0, weight = 1, fundamental = 0, strongest = 0;
        var from = 0;
        for (var h = 1; h <= (cancel ? 12 : Harmonics); h++)
        {
            var center = bin * h;
            // A third of a semitone either side (strings are never exactly in tune), at least half a bin.
            var reach = Math.Max(0.5, center * 0.02);
            while (from < _peakCount && _peakBin[from] < center - reach) from++;
            double peak = 0;
            for (var p = from; p < _peakCount && _peakBin[p] <= center + reach; p++)
            {
                peak = Math.Max(peak, _peakLevel[p]);
                if (cancel) _peakLevel[p] = 0;
            }
            if (h == 1) fundamental = peak;
            strongest = Math.Max(strongest, peak);
            sum += peak * weight;
            weight *= 0.8;
        }
        // A note sounds at its own frequency too. Without that it is the octave (or more) below notes that do sound:
        // A1 "explains" A2 and E3 together, but nobody played it.
        return fundamental < strongest * 0.2 ? 0 : sum;
    }
}
