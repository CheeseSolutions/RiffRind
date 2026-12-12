using RiffRind.Music;
using RiffRind.Music.Guitar;

namespace RiffRind.AppCore;

/// <summary>What the 12th fret says about a string's length.</summary>
public enum Intonation { Unmeasured, Fine, Sharp, Flat }

/// <summary>
/// The set-up check (docs/flows.md, Tuner): whether a guitar stays in tune up the neck. String by string, lowest
/// first, the open string and then the same string at the 12th fret, which should be exactly an octave higher.
/// Sharp at the 12th fret: the string is too short, the saddle goes back; flat: forward. It measures by itself as
/// the notes are played (call <see cref="Update"/> every frame). One thread (the UI's).
/// </summary>
public sealed class IntonationCheck : IDisposable
{
    /// <summary>Steady readings a measurement takes, and how far from the expected note one may be to count.</summary>
    public const int Readings = 14;
    private const double ReachCents = 70;
    /// <summary>An octave this close counts as fine.</summary>
    public const double FineCents = 3;

    private readonly TunerSession _tuner;
    private readonly SettingsStore _settings;
    private readonly double[] _open, _fretted;
    private readonly double[] _collected = new double[Readings];
    private int _lastFrequencyHash;

    public IntonationCheck(EngineSession engine, SettingsStore settings, int seat)
    {
        _settings = settings;
        _tuner = new TunerSession(engine, settings, seat) { Chromatic = true };
        Tuning = _tuner.Tuning;
        _open = new double[Tuning.StringCount];
        _fretted = new double[Tuning.StringCount];
        Again();
    }

    public Tuning Tuning { get; }
    public int Seat => _tuner.Seat;
    /// <summary>The string being measured (an index, lowest first); <see cref="Tuning"/>'s count when all are done.</summary>
    public int String { get; private set; }
    /// <summary>The 12th fret is asked for, not the open string.</summary>
    public bool AtTwelfth { get; private set; }
    public bool Done => String >= Tuning.StringCount;
    /// <summary>Readings collected for the note asked for, of <see cref="Readings"/>.</summary>
    public int Count { get; private set; }
    /// <summary>How loud the string sounds now, 0 to 1 (nothing heard: 0).</summary>
    public float Level => _tuner.Live ? (float)Math.Clamp(_tuner.Reading.Rms / 0.08, 0, 1) : 0;

    /// <summary>The open string's offset from its note, in cents; NaN until measured.</summary>
    public double Open(int s) => _open[s];
    /// <summary>The 12th fret against the open string's octave, in cents; NaN until measured.</summary>
    public double Offset(int s) => _fretted[s] - _open[s];
    public Intonation Verdict(int s) =>
        double.IsNaN(_fretted[s]) ? Intonation.Unmeasured : Math.Abs(Offset(s)) <= FineCents ? Intonation.Fine : Offset(s) > 0 ? Intonation.Sharp : Intonation.Flat;

    /// <summary>On to the next string without measuring this one.</summary>
    public void Skip()
    {
        String++;
        AtTwelfth = false;
        Count = 0;
    }

    /// <summary>Everything forgotten; from the lowest string again.</summary>
    public void Again()
    {
        Array.Fill(_open, double.NaN);
        Array.Fill(_fretted, double.NaN);
        String = 0;
        AtTwelfth = false;
        Count = 0;
    }

    /// <summary>Every frame: collects steady readings near the note asked for; enough of them make the measurement (their median). True when one was made.</summary>
    public bool Update()
    {
        _tuner.Active = true;
        _tuner.Update();
        if (Done) return false;
        var reading = _tuner.Reading;
        if (!_tuner.Live || !reading.Refined) return false;
        // A reading counts once, however many frames show it.
        var hash = reading.Frequency.GetHashCode();
        if (hash == _lastFrequencyHash) return false;
        _lastFrequencyHash = hash;
        var expected = Notes.Frequency(Tuning.Strings[String] + (AtTwelfth ? 12 : 0), _settings.Machine.ReferenceA);
        var cents = Notes.Cents(reading.Frequency, expected);
        if (Math.Abs(cents) > ReachCents) { Count = 0; return false; } // another note: start over
        _collected[Count++] = cents;
        if (Count < Readings) return false;
        Array.Sort(_collected);
        var median = _collected[Readings / 2];
        Count = 0;
        if (AtTwelfth)
        {
            _fretted[String++] = median;
            AtTwelfth = false;
        }
        else
        {
            _open[String] = median;
            AtTwelfth = true;
        }
        return true;
    }

    public void Dispose() => _tuner.Dispose();
}
