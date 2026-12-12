using RiffRind.Analysis.Detection;
using RiffRind.Analysis.Guitar;
using RiffRind.Analysis.Timing;
using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Music.Guitar;

namespace RiffRind.AppCore;

public enum GuitarCalibrationStep
{
    Idle,
    /// <summary>The strings are muted: the input's noise floor is measured.</summary>
    Silence,
    /// <summary>Each string is picked open and at the 5th fret.</summary>
    Plucks,
    /// <summary>Everything was picked or skipped: <see cref="GuitarCalibrationRun.Profile"/> is ready to save.</summary>
    Done,
}

public enum GuitarFeedbackKind { None, NoTap, NoiseOk, NoiseHigh, NoPitch, WrongNote, PluckOk, PluckClipped }

/// <summary>
/// What the last step found, for a screen to put into words. <see cref="Db"/>: the noise floor or the pluck's level
/// (its peak when it clipped); <see cref="Midi"/>: the expected note; <see cref="HeardMidi"/>: what was heard instead.
/// </summary>
public readonly record struct GuitarFeedback(GuitarFeedbackKind Kind, double Db = 0, int Midi = 0, int HeardMidi = 0, double Cents = 0)
{
    public bool IsProblem => Kind is GuitarFeedbackKind.NoTap or GuitarFeedbackKind.NoiseHigh or GuitarFeedbackKind.NoPitch
        or GuitarFeedbackKind.WrongNote or GuitarFeedbackKind.PluckClipped;
}

/// <summary>
/// Calibrates a guitar for note detection (M9): two seconds of muted strings (the input's noise floor), then each
/// string open and at the 5th fret (how it sits against the player's tuning, its level, its partials). The result
/// is a <see cref="GuitarProfile"/> that <see cref="Save"/> puts into the player's profile. No screen: a panel or a
/// setup step draws it and calls <see cref="Update"/> every frame. One thread (the UI's).
/// </summary>
public sealed class GuitarCalibrationRun : IDisposable
{
    private const double SilenceSettle = 0.5, SilenceSeconds = 2;
    /// <summary>The fret each string is also picked at.</summary>
    public const int Fretted = 5;

    private readonly EngineSession _engine;
    private readonly SettingsStore _settings;
    private readonly float[] _chunk = new float[4096];
    private readonly List<long> _onsets = [];
    private readonly List<double> _blocks = [];
    private EngineTap? _tap;
    private int _rate;
    private (int String, int Fret)[] _targets = [];
    // The stream since the run started: absolute tap indices from _base.
    private float[] _stream = [];
    private long _base, _written, _pendingOnset = -1;
    private double _blockSum;
    private int _blockFill;
    private OnsetDetector? _detector;
    private PluckAnalyzer? _analyzer;

    public GuitarCalibrationRun(EngineSession engine, SettingsStore settings)
    {
        _engine = engine;
        _settings = settings;
        engine.Stopping += _ => { if (Active) Cancel(); };
    }

    public GuitarCalibrationStep Step { get; private set; }
    public bool Active => Step is GuitarCalibrationStep.Silence or GuitarCalibrationStep.Plucks;
    /// <summary>The tuning being calibrated against (the player's when the run started).</summary>
    public Tuning Tuning { get; private set; } = TuningPresets.Default;
    /// <summary>What is picked, in order: every string open and at <see cref="Fretted"/>.</summary>
    public IReadOnlyList<(int String, int Fret)> Targets => _targets;
    /// <summary>The index into <see cref="Targets"/> of what to pick now.</summary>
    public int Target { get; private set; }
    /// <summary>How far the silence step is, 0 to 1.</summary>
    public double SilenceProgress => _rate > 0 ? Math.Clamp((_written / (double)_rate - SilenceSettle) / SilenceSeconds, 0, 1) : 0;
    /// <summary>The input's level in dBFS, with a slow fall (a meter while picking).</summary>
    public double LevelDb { get; private set; } = -120;
    public GuitarFeedback Feedback { get; private set; }
    /// <summary>What was measured so far.</summary>
    public GuitarProfile Profile { get; private set; } = new();

    /// <summary>The seat whose gear is calibrated.</summary>
    public int Seat { get; set; }
    private string _gear = "";

    /// <summary>Starts a run on the seat's gear: its input and tuning. False when the input can't be tapped.</summary>
    public bool Start(string name)
    {
        Cancel();
        var input = Seat;
        _rate = (int)_engine.Status.SampleRate;
        var seat = input < _settings.Roster.Seats.Count ? _settings.Roster.Seats[input] : null;
        _gear = seat?.Gear.Id ?? "";
        if (seat is not null) Tuning = _settings.Machine.TuningOf(seat.Gear);
        _tap = _rate > 0 && seat is not null ? _engine.Engine.OpenTap(TapSpec.Listening(input)) : null;
        if (_tap is null)
        {
            Feedback = new GuitarFeedback(GuitarFeedbackKind.NoTap);
            return false;
        }
        _tap.Ring.SkipTo(0);
        _targets = [.. Enumerable.Range(0, Tuning.StringCount).SelectMany(s => new[] { (s, 0), (s, Fretted) })];
        Target = 0;
        _stream = new float[_rate * 3];
        _base = _tap.Ring.ReadPosition;
        _written = 0;
        _blocks.Clear();
        _blockSum = 0;
        _blockFill = 0;
        _pendingOnset = -1;
        _analyzer = new PluckAnalyzer(_rate);
        Profile = new GuitarProfile { Name = name, Tuning = [.. Tuning.Strings], Measured = DateTime.Now };
        Feedback = default;
        Step = GuitarCalibrationStep.Silence;
        return true;
    }

    /// <summary>Ends the run without a profile.</summary>
    public void Cancel()
    {
        Close();
        Step = GuitarCalibrationStep.Idle;
    }

    /// <summary>Leaves out what would be picked now.</summary>
    public void Skip()
    {
        if (Step == GuitarCalibrationStep.Plucks) Advance();
    }

    /// <summary>Makes the finished profile the gear's calibration.</summary>
    public void Save(string name)
    {
        if (Step != GuitarCalibrationStep.Done) return;
        Profile.Name = name.Trim();
        if (_settings.Machine.FindGear(_gear) is { } gear) _settings.Set(gear.WithCalibration(Profile));
        Step = GuitarCalibrationStep.Idle;
    }

    /// <summary>The finished profile is not wanted.</summary>
    public void Discard()
    {
        if (Step == GuitarCalibrationStep.Done) Step = GuitarCalibrationStep.Idle;
    }

    private void Close()
    {
        _tap?.Dispose();
        _tap = null;
        _detector = null;
    }

    private float At(long index) => _stream[(index - _base) % _stream.Length];

    /// <summary>Every frame while the run is active: reads what arrived and advances the steps.</summary>
    public void Update()
    {
        if (!Active || _tap?.Ring is not { } tap) return;
        while (true)
        {
            var first = tap.ReadPosition;
            var n = tap.Read(_chunk);
            if (n == 0) break;
            var chunk = _chunk.AsSpan(0, n);
            double peak = 0;
            for (var i = 0; i < n; i++)
            {
                _stream[(first + i - _base) % _stream.Length] = chunk[i];
                peak = Math.Max(peak, Math.Abs(chunk[i]));
            }
            _written = first + n - _base;
            LevelDb = Math.Max(20 * Math.Log10(Math.Max(1e-6, peak)), LevelDb - 1.5);
            if (Step == GuitarCalibrationStep.Silence)
            {
                Silence(chunk);
            }
            else if (Step == GuitarCalibrationStep.Plucks && _detector is not null)
            {
                _onsets.Clear();
                _detector.Process(chunk, first, _onsets);
                if (_pendingOnset < 0 && _onsets.Count > 0) _pendingOnset = _onsets[0];
            }
        }
        if (Step == GuitarCalibrationStep.Plucks && _pendingOnset >= 0 && _analyzer is not null && _base + _written >= _pendingOnset + _analyzer.Length)
            AnalyzePluck();
    }

    private void Silence(ReadOnlySpan<float> chunk)
    {
        var block = _rate / 100;
        var settle = (long)(SilenceSettle * _rate);
        var start = _written - chunk.Length;
        for (var i = 0; i < chunk.Length; i++)
        {
            if (start + i < settle) continue;
            _blockSum += chunk[i] * (double)chunk[i];
            if (++_blockFill < block) continue;
            _blocks.Add(Math.Sqrt(_blockSum / block));
            _blockSum = 0;
            _blockFill = 0;
        }
        if (_written < settle + (long)(SilenceSeconds * _rate)) return;
        _blocks.Sort();
        var noise = _blocks.Count > 0 ? _blocks[_blocks.Count / 2] : 1e-5;
        Profile.NoiseRms = noise;
        var db = 20 * Math.Log10(Math.Max(1e-9, noise));
        // Above -40 dBFS while muted: the cable, the gain, or the strings weren't muted. The run goes on anyway.
        Feedback = new GuitarFeedback(db > -40 ? GuitarFeedbackKind.NoiseHigh : GuitarFeedbackKind.NoiseOk, db);
        // An onset must stand well clear of the noise; single plucks are quieter than the strums the A/V test expects.
        _detector = new OnsetDetector(_rate) { Refractory = 0.5, MinimumLevel = (float)Math.Max(0.002, noise * 10) };
        _pendingOnset = -1;
        Step = GuitarCalibrationStep.Plucks;
    }

    private void AnalyzePluck()
    {
        var onset = _pendingOnset;
        _pendingOnset = -1;
        var length = _analyzer!.Length;
        if (_base + _written - onset > _stream.Length) return;   // fell behind: wait for the next pluck
        var samples = new float[length];
        for (var i = 0; i < length; i++) samples[i] = At(onset + i);
        var (str, fret) = _targets[Target];
        var midi = Tuning.Strings[str] + fret;
        var r = _analyzer.Analyze(samples, str, fret, midi);
        if (!r.Matches)
        {
            Feedback = double.IsNaN(r.HeardMidi)
                ? new GuitarFeedback(GuitarFeedbackKind.NoPitch, Midi: midi)
                : new GuitarFeedback(GuitarFeedbackKind.WrongNote, Midi: midi, HeardMidi: (int)Math.Round(r.HeardMidi));
            return;
        }
        Profile.Plucks.Add(r.Sample);
        var clipped = r.Sample.PeakDb > -1;
        Feedback = new GuitarFeedback(clipped ? GuitarFeedbackKind.PluckClipped : GuitarFeedbackKind.PluckOk,
            clipped ? r.Sample.PeakDb : r.Sample.LevelDb, midi, Cents: r.Sample.Cents);
        Advance();
    }

    private void Advance()
    {
        _pendingOnset = -1;
        if (++Target < _targets.Length) return;
        Close();
        Step = GuitarCalibrationStep.Done;
    }

    /// <summary>An open string this far from where the whole guitar sits is out of tune with the others.</summary>
    public const double OutOfTuneCents = 10;
    /// <summary>Plucks less than this far above the noise are too quiet for a reliable detection.</summary>
    public const double QuietDb = 25;

    /// <summary>The strings (1 = highest, as players count) whose open pluck was out of tune with the rest of the guitar.</summary>
    public IReadOnlyList<int> OutOfTuneStrings() =>
        [.. Profile.Plucks.Where(x => x.Fret == 0 && Math.Abs(x.Cents - Profile.TuningOffsetCents) > OutOfTuneCents).Select(x => Tuning.StringCount - x.String)];

    /// <summary>The plucks were barely louder than the guitar's noise.</summary>
    public bool TooQuiet => Profile.SignalToNoiseDb < QuietDb;

    /// <summary>Fewer than half the notes asked for were caught.</summary>
    public bool TooFew => Profile.Plucks.Count < Targets.Count / 2;

    public void Dispose() => Close();
}
