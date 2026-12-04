using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Play.Playback;
using Fretbuzz.Synth;
using Fretbuzz.Charts;
using Fretbuzz.Play;
using System.Diagnostics;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// One run of a lesson's exercise chart for the player on <see cref="Seat"/> (docs/learn.md §1):
/// <list type="bullet">
/// <item><b>Listen</b>: a synthesized guitar plays the chart through the seat's tone, with the click mixed in, and
/// the views follow what is heard (<see cref="PartAudition"/>). Without audio the chart moves on a plain timer.</item>
/// <item><b>Try</b>: the chart is opened as the song being played, its audio a metronome; the player's notes are
/// judged as in practice, waiting for each note when <see cref="Wait"/> is set.</item>
/// </list>
/// Nothing of it goes into the song progress or the last song. UI thread; one at a time.
/// </summary>
public sealed class LessonRun : IDisposable
{
    /// <summary>The click's level in a listen (it goes through the tone, so it stays under the guitar).</summary>
    private const float ListenClick = 0.18f;

    private readonly AppHost _app;
    private readonly Song _song;
    private readonly Stopwatch _timer = new();
    private bool _listening, _trying, _wasHolding, _started, _recording;
    private Task<LessonTake?>? _take;
    private PlayDetection? _detection;
    private SongPart? _part;
    private readonly Chart _own;
    private readonly Part? _backing;
    /// <summary>The backing's level under the part (both go through the tone in a listen).</summary>
    private const float BackingLevel = 0.5f;

    /// <param name="backing">Chords or a drone under the exercise (<see cref="Learn.Exercise.Backing"/>), heard in a listen and a try.</param>
    public LessonRun(AppHost app, Song song, int seat, Part? backing = null)
    {
        _app = app;
        _song = song;
        _backing = backing;
        Seat = seat;
        // (The chart of the lesson's part, as the seat's player plays that kind of instrument.)
        Chart = _own = ChartFactory.Make(song, song.Parts[0], Instruments.Of(song.Parts[0].Instrument).PlayedBy(app.Settings.ProfileOf(seat), app.Settings.Machine, app.Settings.GearOf(seat)));
    }

    /// <summary>A bend being played in a try: how far it should go (semitones) and how far off the heard pitch is (cents; null: not heard near it).</summary>
    public readonly record struct BendReading(double Target, double? Cents);

    // The live bend meter (docs/learn.md §6.4): a pitch listener while a try of a chart with bends runs.
    private NoteListener? _pitch;
    private readonly Stopwatch _frame = new();

    /// <summary>The bend at the chart's time in a try, measured live; null when no bend sounds now.</summary>
    public BendReading? Bend { get; private set; }

    public int Seat { get; }
    /// <summary>The chart as the views draw it.</summary>
    public Chart Chart { get; private set; }
    /// <summary>The judged notes of a try (null while listening, or when nothing is judged: no seat, detection off).</summary>
    public NoteResults? Results => _trying ? _detection?.Results : null;
    public bool Listening => _listening;
    public bool Trying => _trying;
    /// <summary>A try waits at each note until it is played.</summary>
    public bool Wait { get; private set; }
    /// <summary>The song waits for a note right now.</summary>
    public bool Holding => _detection?.Holding ?? false;
    /// <summary>The audio is running (a listen without it is silent; a try without it is not judged).</summary>
    public bool Audible => _app.Engine.IsRunning;
    /// <summary>The seat's notes are judged in a try.</summary>
    public bool Judged => _trying && (_detection?.Listening ?? false);

    /// <summary>The chart time to draw now.</summary>
    public double ViewTime
    {
        get
        {
            var session = _app.Session;
            if (_trying) return session.ViewTime;
            if (!_listening) return 0;
            var audition = _app.Audition;
            return audition.Playing || _started
                ? audition.Time - session.OutputLatency + session.VideoLatency
                : _timer.Elapsed.TotalSeconds;
        }
    }

    /// <summary>The run reached the chart's end (then <see cref="Stop"/> it).</summary>
    public bool Finished { get; private set; }

    /// <summary>Hits among the chart's notes so far, and how many notes it has.</summary>
    public (int Hits, int Notes) Score
    {
        get
        {
            if (Results is not { } results) return (0, Chart.Sounds.Length);
            var hits = 0;
            foreach (var state in results.State) if (state == NoteState.Hit) hits++;
            return (hits, results.State.Length);
        }
    }

    /// <summary>The last try's score when it ended (by its end or by <see cref="Stop"/>), and whether its notes were judged; null before one.</summary>
    public (int Hits, int Notes, bool Judged, bool Wait)? LastTry { get; private set; }

    /// <summary>
    /// The timing of the last try's hits: the mean (seconds, late positive) and the spread (standard deviation);
    /// null with fewer than four timed hits.
    /// </summary>
    public (double Mean, double Spread)? LastTiming { get; private set; }

    private static void AddBacking(float[] samples, int rate, Part backing, float level = BackingLevel)
    {
        var rendered = PartSynth.Render(backing, 0, samples.Length / (double)rate, rate, seed: 7);
        for (var i = 0; i < samples.Length && i < rendered.Length; i++) samples[i] += level * rendered[i];
    }

    /// <summary>Plays the chart for the player to hear and watch.</summary>
    public void Listen()
    {
        Stop();
        _listening = true;
        Finished = false;
        _started = false;
        var beats = _song.Beats;
        var end = _song.Length;
        var backing = _backing;
        if (!_app.Audition.Play(_song.Parts[0], 0, end, Seat, (samples, rate) =>
            {
                if (backing is not null) AddBacking(samples, rate, backing);
                Clicks.Mix(samples, rate, 0, beats, ListenClick);
            }))
            _timer.Restart(); // no audio: the chart moves without sound
    }

    /// <summary>
    /// The last try's recording, measured; null while it is being read or when there is none (no input, nothing
    /// heard). Polled.
    /// </summary>
    public LessonTake? LastTake => _take is { IsCompletedSuccessfully: true } t ? t.Result : null;
    /// <summary>The last try's recording is still being read and measured.</summary>
    public bool ReadingTake => _take is { IsCompleted: false };

    /// <summary>Plays the last try's recording, from its first note to its end, through the seat's tone.</summary>
    public bool PlayTake()
    {
        if (LastTake is not { } take) return false;
        if (Sounding is not { } sounding) return false;
        Stop();
        return _app.Audition.Play(take.Stretch(sounding.From, sounding.To), take.Rate, Seat);
    }

    /// <summary>Plays the example (the chart on the synthesized guitar, without the click or the views), for comparing with the take.</summary>
    public bool PlayExample()
    {
        if (Sounding is not { } sounding) return false;
        Stop();
        return _app.Audition.Play(_song.Parts[0], sounding.From - 0.3, sounding.To + 0.5, Seat);
    }

    /// <summary>From the part's first note to the end of its last to ring out; null without notes.</summary>
    private (double From, double To)? Sounding
    {
        get
        {
            var notes = _song.Parts[0].PitchNotes();
            return notes.Length == 0 ? null : (notes[0].Time, notes.Max(n => n.End));
        }
    }

    /// <summary>Starts a try: the chart from its count-in, judged; <paramref name="wait"/>: the song waits at each note until it is played.</summary>
    public void Try(bool wait)
    {
        Stop();
        Wait = wait;
        Finished = false;
        _trying = true;
        _app.BeginPlay();
        var song = new Song
        {
            Info = _song.Info, Beats = _song.Beats, Tempos = _song.Tempos, TimeSignatures = _song.TimeSignatures,
            Sections = _song.Sections, Parts = _song.Parts,
        };
        // The backing in a try is the synthesized guitar without the tone (the song's audio doesn't go through it).
        var under = Array.Empty<float>();
        if (_backing is not null)
        {
            under = new float[(int)((song.Length + 1) * 48000)];
            AddBacking(under, 48000, _backing, 0.35f);
        }
        var wav = Clicks.Wav(song.Beats, song.Length + 1, under: under);
        song.Audio = new SongAudio { Format = "wav", Name = "click", Open = () => new MemoryStream(wav, writable: false) };
        var session = _app.Session;
        session.Speed = 1;
        session.Loop = null;
        // Every place up to the seat plays the one part, so the seat's detection finds it; the chart is planned for
        // the seat's player, as the one that was watched.
        session.Open(new LibraryEntry { Path = "lesson:" + song.Info.Title, Title = song.Info.Title, Format = "lesson" }, song,
            [.. Enumerable.Repeat(0, Seat + 1)], [.. Enumerable.Repeat<PlayedBy?>(_own.PlayedBy, Seat + 1)]);
        _part = session.Parts.Count > Seat ? session.Parts[Seat] : null;
        if (_part is not null) Chart = _part.Chart;
        session.Clock?.Seek(0);
        _detection = _app.Detection(Seat);
        // (The live bend meter is the guitar's: a string pushed to a pitch.)
        if (_song.Parts[0] is GuitarPart bent && bent.Notes.Exists(n => n.MaxBend > 0))
        {
            _pitch = new NoteListener(_app.Engine, _app.Settings, Seat);
            _frame.Restart();
        }
        _detection.WaitForNotes = wait;
        session.Clock?.Play();
    }

    /// <summary>Every frame while the run shows: detection, waiting for notes, the end.</summary>
    public void Update()
    {
        if (_listening)
        {
            var audition = _app.Audition;
            _started |= audition.Playing;
            if (_timer.IsRunning ? _timer.Elapsed.TotalSeconds >= _song.Length : _started && !audition.Playing) Finished = true;
            return;
        }
        if (!_trying || _detection is null) return;
        // The try is recorded from when detection hears the input (for playing it back and measuring it).
        if (!_recording && _detection.Listening)
        {
            _recording = true;
            _detection.StartTake(_app.Paths.LessonTakeFile);
        }
        var session = _app.Session;
        session.Update();
        _detection.Update();
        MeasureBend(session.ChartTime);
        var holding = _detection.Holding;
        if (_wasHolding && !holding) session.Clock?.Play();
        _wasHolding = holding;
        if (!holding && session.ChartTime >= _song.Length - 0.25) Finished = true;
    }

    /// <summary>Ends what runs: the audition stops, a try's song is closed and the seats are free again.</summary>
    public void Stop()
    {
        if (_listening)
        {
            _app.Audition.Stop();
            _timer.Reset();
            _listening = false;
        }
        if (!_trying) return;
        var (hits, notes) = Score;
        LastTry = (hits, notes, Judged, Wait);
        LastTiming = Timing(Results);
        _trying = false;
        var recorded = _recording && _detection is not null;
        _pitch?.Dispose();
        _pitch = null;
        Bend = null;
        _detection?.StopTake();
        _detection?.Dispose(); // joins the detection thread: the WAV is closed after this
        _detection = null;
        _recording = false;
        if (recorded)
        {
            var path = _app.Paths.LessonTakeFile;
            // (Techniques are measured on a guitar's take: the meters are the guitar's.)
            var track = _song.Parts[0] as GuitarPart;
            _take = Task.Run(() =>
            {
                var take = LessonTake.Load(path);
                if (track is not null) take?.Measure(track);
                return take;
            });
        }
        var session = _app.Session;
        session.Clock?.Pause();
        _app.SongTones.Release();
        session.Close();
        _app.Settings.SeatsFrozen = false;
        Chart = _own;
    }

    private void MeasureBend(double now)
    {
        Bend = null;
        if (_pitch is null || _song.Parts[0] is not GuitarPart track) return;
        var dt = _frame.Elapsed.TotalSeconds;
        _frame.Restart();
        _pitch.Update(dt);
        foreach (var n in track.Notes)
        {
            if (n.Time > now) break;
            if ((n.MaxBend <= 0 && n.Bend is not { Length: > 0 }) || now > n.Time + Math.Max(n.Sustain, 0.3)) continue;
            var semitones = n.BendAt(now);
            if (semitones < 0.1) continue; // not bent (yet): nothing to aim at
            var target = track.Pitch(n) + semitones;
            var heard = _pitch.Midi is { } m && Math.Abs(m - target) < 1.5 ? (m - target) * 100 : (double?)null;
            Bend = new BendReading(semitones, heard);
        }
    }

    private static (double, double)? Timing(NoteResults? results)
    {
        if (results is null) return null;
        double sum = 0, squares = 0;
        var n = 0;
        for (var i = 0; i < results.State.Length; i++)
        {
            var t = results.Timing[i];
            if (results.State[i] != NoteState.Hit || float.IsNaN(t)) continue;
            sum += t;
            squares += t * (double)t;
            n++;
        }
        if (n < 4) return null;
        var mean = sum / n;
        return (mean, Math.Sqrt(Math.Max(0, squares / n - mean * mean)));
    }

    public void Dispose() => Stop();
}
