using RiffRind.Audio.Files;
using RiffRind.Play;
using RiffRind.Play.Playback;
using RiffRind.Songs;
using RiffRind.Songs.Alignment;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;
using RiffRind.Songs.Sync;
using RiffRind.Synth;

namespace RiffRind.AppCore;

/// <summary>An audio file that could be a song's music, and how well its name fits the song (higher is better).</summary>
public readonly record struct AudioCandidate(string Path, int Fit);

/// <summary>What moves with a bar that is moved by hand (<see cref="SongSyncEditor.Move"/>).</summary>
public enum SyncScope
{
    /// <summary>The whole chart: the same shift everywhere.</summary>
    Everything,
    /// <summary>This bar and everything after it; what comes before stays.</summary>
    FromHere,
    /// <summary>Only this bar line; the bars around it stay.</summary>
    Bar,
}

/// <summary>
/// Adding music to a chart that has none, and syncing the two, without a screen. The music plays through the engine
/// with a click on every beat of the chart; the sync is a <see cref="SyncMap"/> changed bar by bar
/// (<see cref="SetOffset"/>) or found by listening (<see cref="AutoSync"/>). <see cref="Save"/> writes it next to the
/// chart and has the library read the song again. UI thread; <see cref="Update"/> once per frame.
/// </summary>
public sealed class SongSyncEditor : IDisposable
{
    /// <summary>Waveform peaks per second of audio.</summary>
    public const int PeakRate = 200;

    private readonly SongSession _session;
    private readonly SongLibrary _songs;
    private readonly Func<IReadOnlyList<string>> _folders;
    private readonly ClickPlan _clicks = new();
    private readonly double[] _bars;
    private CancellationTokenSource? _cancel;
    private Task<(float[] Mono, int Rate, float[] Low, float[] High)>? _decoding;
    private Task<AlignResult>? _aligning;
    private float[]? _mono;
    private int _rate;
    private volatile float _progress;
    private bool _alignWhenDecoded, _click = true;
    private SyncMap _map = SyncMap.Identity;

    /// <param name="session">Plays the music (the song that was open in it is closed).</param>
    /// <param name="songs">Reads the song again after <see cref="Save"/>.</param>
    /// <param name="folders">Where <see cref="FindAudio"/> looks, besides the chart's own folder.</param>
    /// <param name="chart">The song as its file has it (<see cref="SongLibrary.OpenChart"/>): the sync points refer to these times.</param>
    public SongSyncEditor(SongSession session, SongLibrary songs, Func<IReadOnlyList<string>> folders, LibraryEntry entry, Song chart)
    {
        _session = session;
        _songs = songs;
        _folders = folders;
        Entry = entry;
        Chart = chart;
        // Bars from the beat grid; a chart without one gets a "bar" every two seconds.
        var bars = chart.Beats.Where(b => b.IsDownbeat).Select(b => b.Time).ToList();
        if (bars.Count < 2)
        {
            bars.Clear();
            for (var t = 0.0; t <= chart.Length; t += 2) bars.Add(t);
        }
        _bars = [.. bars];
        FirstNote = chart.Parts.Min(t => t.Start) ?? 0;

        if (AddedAudioFile.Load(entry.Path, entry.Index) is { } added)
        {
            _map = added.Map;
            Semitones = added.Semitones;
            var file = added.Resolve(entry.Path);
            if (File.Exists(file)) Open(file, align: false);
            else Problem = new Problem(ProblemKind.MusicNotFound, File: file);
        }
        Dirty = false;
    }

    public LibraryEntry Entry { get; }
    public Song Chart { get; }
    /// <summary>The chart time of every bar's start.</summary>
    public IReadOnlyList<double> Bars => _bars;
    /// <summary>The chart time of the first note of any part.</summary>
    public double FirstNote { get; }

    /// <summary>The music file, or null while there is none.</summary>
    public string? AudioPath { get; private set; }
    /// <summary>Why the music can't be played or read, or null.</summary>
    public Problem? Problem { get; private set; }
    public SyncMap Map => _map;
    /// <summary>How far the recording sounds from the chart, in semitones (found by <see cref="AutoSync"/>).</summary>
    public int Semitones { get; private set; }
    /// <summary>Something changed since the last <see cref="Save"/>.</summary>
    public bool Dirty { get; private set; }

    /// <summary>The waveform: the lowest and highest sample of every 1/<see cref="PeakRate"/> s, once the file is read.</summary>
    public (float[] Low, float[] High)? Peaks { get; private set; }
    /// <summary>The music is being read (for the waveform and <see cref="AutoSync"/>).</summary>
    public bool Reading => _decoding is not null;
    public bool Aligning => _aligning is not null;
    /// <summary>0–1 of reading or aligning.</summary>
    public float Progress => _progress;
    /// <summary>What the last <see cref="AutoSync"/> found (null before one ran; taken over only when it was sure).</summary>
    public AlignResult? Aligned { get; private set; }

    // ---- The music ----

    /// <summary>
    /// The folders an app looks for music in: its song folders and the user's music folder (the player's own
    /// recordings under <see cref="AppPaths.MusicFolder"/> are left out by <see cref="FindAudio"/>).
    /// </summary>
    public static IReadOnlyList<string> MusicFolders(SettingsStore settings) =>
        [AppPaths.DefaultSongsFolder, .. settings.Machine.SongFolders, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)];

    /// <summary>Audio files that could be this song's music: next to the chart and in the folders given, the best fitting names first.</summary>
    /// <summary>The extensions of music a user can add (the decoders on offer).</summary>
    public IReadOnlyList<string> AudioFormats => _session.Decoders.UserExtensions;

    public IReadOnlyList<AudioCandidate> FindAudio()
    {
        var words = Words($"{Entry.Artist} {Entry.Title}");
        var found = new Dictionary<string, AudioCandidate>(StringComparer.Ordinal);
        var chartFolder = Path.GetDirectoryName(Path.GetFullPath(Entry.Path)) ?? ".";
        string[] folders = [chartFolder, .. _folders()];
        // The player's own recordings and takes aren't songs.
        var own = AppPaths.MusicFolder + Path.DirectorySeparatorChar;
        var songs = AppPaths.DefaultSongsFolder + Path.DirectorySeparatorChar;
        foreach (var folder in folders)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 }); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var file in files)
            {
                if (!AudioFormats.Contains(Path.GetExtension(file).TrimStart('.').ToLowerInvariant())) continue;
                var full = Path.GetFullPath(file);
                if (found.ContainsKey(full) || (full.StartsWith(own, StringComparison.Ordinal) && !full.StartsWith(songs, StringComparison.Ordinal))) continue;
                var name = Words(Path.GetFileNameWithoutExtension(full));
                var fit = words.Count(name.Contains) * 2 + (Path.GetDirectoryName(full) == chartFolder ? 1 : 0);
                found[full] = new AudioCandidate(full, fit);
            }
        }
        return [.. found.Values.OrderByDescending(c => c.Fit).ThenBy(c => Path.GetFileName(c.Path), StringComparer.OrdinalIgnoreCase)];
    }

    private static HashSet<string> Words(string text) =>
        [.. new string([.. text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 1)];

    /// <summary>Makes <paramref name="path"/> the song's music and syncs the chart to it by listening.</summary>
    public void SetAudio(string path)
    {
        if (AudioPath is not null && Path.GetFullPath(path) == AudioPath) return;
        _map = SyncMap.Identity;
        Semitones = 0;
        Aligned = null;
        Open(Path.GetFullPath(path), align: true);
        Dirty = true;
    }

    private void Open(string path, bool align)
    {
        Stop();
        AudioPath = path;
        Problem = null;
        Peaks = null;
        _mono = null;
        _alignWhenDecoded = align;
        PublishClicks();
        // Playing: the file again and again from the feeder thread, clicks mixed in.
        if (_session.StartAudio(() => new ClickOverlay(_session.Decoders.Open(path), _clicks)) is null) Problem = new Problem(ProblemKind.NoRoomForMusic);
        // Reading: all of it, for the waveform and for listening where the chart is.
        var cancel = (_cancel = new CancellationTokenSource()).Token;
        _progress = 0;
        _decoding = Task.Run(() =>
        {
            using var reader = _session.Decoders.Open(path);
            var (mono, rate) = reader.ReadMono(p => _progress = p, cancel);
            var per = rate / PeakRate;
            var count = mono.Length / per;
            float[] low = new float[count], high = new float[count];
            for (var i = 0; i < count; i++)
            {
                float min = 0, max = 0;
                foreach (var x in mono.AsSpan(i * per, per))
                {
                    if (x < min) min = x;
                    if (x > max) max = x;
                }
                (low[i], high[i]) = (min, max);
            }
            return (mono, rate, low, high);
        }, cancel);
    }

    /// <summary>The music's length in seconds (0 until it is known).</summary>
    public double Duration => (_session.Clock as SongPlayer)?.Duration ?? 0;

    // ---- Playing ----

    public bool Playing => _session.Clock?.IsPlaying ?? false;
    public void Play() => _session.Clock?.Play();
    public void Pause() => _session.Clock?.Pause();
    public void Seek(double seconds) => _session.Clock?.Seek(Math.Max(0, seconds));
    /// <summary>The audio time being heard now.</summary>
    public double Position => _session.AudioTime;
    /// <summary>The audio time to draw now (ahead by the display's lag).</summary>
    public double ViewPosition => _session.AudioTime + _session.VideoLatency;

    /// <summary>A click on every beat of the chart, where the sync puts it.</summary>
    public bool Click
    {
        get => _click;
        set { _click = value; _clicks.Level = value ? 0.5f : 0; }
    }

    private void PublishClicks()
    {
        var map = _map;
        _clicks.Clicks = [.. Chart.Beats.Select(b => (map.Map(b.Time), b.IsDownbeat)).Where(c => c.Item1 >= 0)];
    }

    // ---- The sync ----

    /// <summary>The bar whose start is nearest to <paramref name="audio"/> seconds into the music.</summary>
    public int BarAt(double audio)
    {
        var chart = _map.Inverse(audio);
        var best = 0;
        for (var i = 1; i < _bars.Length; i++)
            if (Math.Abs(_bars[i] - chart) < Math.Abs(_bars[best] - chart)) best = i;
        return best;
    }

    /// <summary>How much later than the chart says the music plays bar <paramref name="bar"/> (seconds).</summary>
    public double OffsetAt(int bar) => _map.Map(_bars[bar]) - _bars[bar];

    /// <summary>Whether bar <paramref name="bar"/> has a sync point of its own.</summary>
    public bool HasPoint(int bar) => _map.PointAt(_bars[bar]) >= 0;

    /// <summary>
    /// Puts bar <paramref name="bar"/> <paramref name="offset"/> seconds after its chart time: a sync point there.
    /// The first point moves the whole chart; more make it follow the recording from point to point.
    /// </summary>
    public void SetOffset(int bar, double offset) => Change(_map.With(_bars[bar], _bars[bar] + offset));

    /// <summary>
    /// Moves bar <paramref name="bar"/> <paramref name="offset"/> seconds after its chart time, and with it what
    /// <paramref name="scope"/> says (<see cref="Move"/>).
    /// </summary>
    public bool SetOffset(int bar, double offset, SyncScope scope) => Move(bar, offset - OffsetAt(bar), scope);

    /// <summary>
    /// Moves the music's time of bar <paramref name="bar"/> by <paramref name="seconds"/> (later when positive), and
    /// with it: <see cref="SyncScope.Everything"/> the whole chart; <see cref="SyncScope.FromHere"/> the rest of the
    /// song (what comes before stays where it is heard); <see cref="SyncScope.Bar"/> only that bar line (its
    /// neighbours stay). The bars that must stay get sync points where they are now, so that nothing else moves.
    /// False when the move would make the music run backwards or absurdly fast (nothing changes then).
    /// </summary>
    public bool Move(int bar, double seconds, SyncScope scope)
    {
        if (seconds == 0) return true;
        const double near = 1e-3;
        var at = _bars[bar];
        if (scope == SyncScope.Everything || (scope == SyncScope.FromHere && bar == 0))
        {
            Change(_map.IsIdentity ? new SyncMap([new SyncPoint(at, at + seconds)]) : new SyncMap(_map.Points.Select(p => p with { Audio = p.Audio + seconds })));
            return true;
        }
        var points = _map.Points.ToList();
        bool Any(Func<double, bool> where) => points.Exists(p => where(p.Chart));
        // A point where the map has it already changes nothing by itself.
        void Pin(double chart)
        {
            if (!Any(c => Math.Abs(c - chart) < near)) points.Add(new SyncPoint(chart, _map.Map(chart)));
        }
        // What comes before stays: a point on the bar before, and one further back so that the stretch before the
        // first point (which carries on at the first stretch's tempo) doesn't tilt with it.
        if (bar > 0)
        {
            var before = _bars[bar - 1];
            if (!Any(c => c >= before - near && c < at - near)) Pin(before);
            if (bar > 1 && !Any(c => c < before - near)) Pin(_bars[0]);
        }
        var last = _bars.Length - 1;
        if (scope == SyncScope.Bar && bar < last)
        {
            var after = _bars[bar + 1];
            if (!Any(c => c > at + near && c <= after + near)) Pin(after);
            if (bar + 1 < last && !Any(c => c > after + near)) Pin(_bars[last]);
        }
        // From here on: the rest moves as one, so it needs a point after this one to keep its tempo.
        if (scope == SyncScope.FromHere && bar < last && !Any(c => c > at + near)) Pin(_bars[last]);
        Pin(at);
        for (var i = 0; i < points.Count; i++)
        {
            var c = points[i].Chart;
            if (scope == SyncScope.Bar ? Math.Abs(c - at) < near : c >= at - near) points[i] = points[i] with { Audio = points[i].Audio + seconds };
        }
        var moved = new SyncMap(points);
        if (moved.Points.Count != points.Count) return false; // a stretch would have run backwards
        Change(moved);
        return true;
    }

    /// <summary>The chart time to draw the chart's views at now (<see cref="ViewPosition"/> through the sync).</summary>
    public double ViewChartTime => _map.Inverse(ViewPosition);

    /// <summary>Removes bar <paramref name="bar"/>'s sync point: the bar goes back onto the line between its neighbours.</summary>
    public void RemovePoint(int bar)
    {
        if (_map.PointAt(_bars[bar]) is >= 0 and var at) Change(_map.Without(at));
    }

    /// <summary>Moves the whole chart so that its first note is at <paramref name="audio"/> seconds (every sync point with it).</summary>
    public void StartAt(double audio) => StartAt(audio, FirstNote);

    /// <summary>
    /// Moves the whole chart so that chart time <paramref name="first"/> (a part's first note) is at
    /// <paramref name="audio"/> seconds (every sync point with it).
    /// </summary>
    public void StartAt(double audio, double first)
    {
        var shift = audio - _map.Map(first);
        Change(_map.IsIdentity ? new SyncMap([new SyncPoint(first, audio)]) : new SyncMap(_map.Points.Select(p => p with { Audio = p.Audio + shift })));
    }

    /// <summary>The chart time of <paramref name="track"/>'s first note (<see cref="FirstNote"/> when it has none).</summary>
    public double FirstNoteOf(GuitarPart track) => track.Notes.Count == 0 ? FirstNote : track.Notes.Min(n => n.Time);

    /// <summary>Forgets every sync point.</summary>
    public void Clear() => Change(SyncMap.Identity);

    private void Change(SyncMap map)
    {
        _map = map;
        Dirty = true;
        PublishClicks();
    }

    /// <summary>
    /// Listens where the recording plays the chart's notes (<see cref="AudioAligner"/>), in the background. When it
    /// is sure, its sync points replace the current ones; <see cref="Aligned"/> says what it found either way.
    /// </summary>
    public void AutoSync()
    {
        if (Aligning || AudioPath is null) return;
        if (_mono is not { } mono) { _alignWhenDecoded = Reading; return; }
        var rate = _rate;
        var cancel = (_cancel ??= new CancellationTokenSource()).Token;
        _progress = 0;
        Aligned = null;
        _aligning = Task.Run(() => AudioAligner.Align(Chart, mono, rate, p => _progress = p, cancel), cancel);
    }

    /// <summary>Every frame: takes over what the background work finished.</summary>
    public void Update()
    {
        if (_decoding is { IsCompleted: true } decoded)
        {
            _decoding = null;
            if (decoded.IsCompletedSuccessfully)
            {
                (_mono, _rate, var low, var high) = decoded.Result;
                Peaks = (low, high);
                if (_alignWhenDecoded) AutoSync();
            }
            else if (!decoded.IsCanceled)
            {
                Problem = new Problem(ProblemKind.MusicUnreadable, decoded.Exception?.InnerException?.Message ?? "", AudioPath ?? "");
            }

            _alignWhenDecoded = false;
        }
        if (_aligning is { IsCompleted: true } aligned)
        {
            _aligning = null;
            if (aligned.IsCompletedSuccessfully)
            {
                Aligned = aligned.Result;
                if (aligned.Result.Found)
                {
                    Semitones = aligned.Result.Semitones;
                    Change(aligned.Result.Map);
                }
            }
            else if (!aligned.IsCanceled)
            {
                Problem = new Problem(ProblemKind.MusicSyncFailed, aligned.Exception?.InnerException?.Message ?? "");
            }
        }
        if (Problem is null && _session.Error is { } playing) Problem = new Problem(ProblemKind.MusicUnreadable, playing, AudioPath ?? "");
    }

    // ---- Keeping it ----

    /// <summary>
    /// Writes the music and its sync next to the chart and has the library read the song again in the background (an
    /// import that fails shows in the library's errors). False and <paramref name="error"/> when the folder can't be
    /// written. The returned task (null on failure) ends when the song list is up to date; it never faults.
    /// </summary>
    public Task? Save(out string? error)
    {
        error = null;
        try
        {
            AddedAudioFile.Save(Entry.Path, Entry.Index, AudioPath is null ? null : AddedAudio.From(Entry.Path, AudioPath, _map, Semitones));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error = e.Message;
            return null;
        }
        Dirty = false;
        var (songs, path) = (_songs, Entry.Path);
        return Task.Run(() =>
        {
            // The chart's files can vanish meanwhile; the next scan reads the folder again.
            try { songs.Reimport(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        });
    }

    /// <summary>Takes the music off the song again (the audio file itself stays).</summary>
    public void RemoveAudio()
    {
        Stop();
        AudioPath = null;
        Peaks = null;
        _mono = null;
        _map = SyncMap.Identity;
        Semitones = 0;
        Aligned = null;
        Problem = null;
        Dirty = true;
    }

    private void Stop()
    {
        _cancel?.Cancel();
        _cancel = null;
        _decoding = null;
        _aligning = null;
        _session.Close();
    }

    public void Dispose() => Stop();
}
