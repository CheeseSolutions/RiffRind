using RiffRind.Audio.Engine;
using RiffRind.Audio.Files;
using RiffRind.Play;
using RiffRind.Plugins;
using RiffRind.Plugins.Native;
using RiffRind.Songs;
using RiffRind.Songs.Library;

namespace RiffRind.AppCore;

/// <summary>
/// The running application without its screens: settings, the engine, tones, plugins, songs and the song being
/// played. Created once at start-up; the screens get it and call <see cref="Update"/> every frame.
/// One thread (the UI's).
/// </summary>
public sealed class AppHost : IDisposable
{
    /// <param name="engine">The engine to run (owned from here on).</param>
    /// <param name="formats">The song formats the app offers (composition at the edge, ADR 0011).</param>
    /// <param name="decoders">The audio decoders the app offers, likewise.</param>
    /// <param name="foundSongFolders">Song folders the app finds by itself (e.g. a game's install), besides the default and the user's.</param>
    /// <param name="engineNote">Why the engine isn't the isolated one, or null.</param>
    public AppHost(IEngine engine, AppPaths paths, IReadOnlyList<ISongFormat> formats, AudioDecoders decoders,
        Func<IEnumerable<string>>? foundSongFolders = null, string? engineNote = null)
    {
        Paths = paths;
        Settings = new SettingsStore(paths);
        Engine = new EngineSession(engine, Settings, engineNote);
        Plugins = new PluginLibrary(paths.PluginsDirectory);
        NativePlugins = new NativePluginCatalog(paths.NativePluginCache);
        NativePlugins.Rescan(); // new and changed files only; the cache makes this quick
        Tones = new ToneService(engine, Settings, Plugins, NativePlugins);
        Resources = new ResourceNames(Settings);
        Progress = new ProgressStore(paths);
        Songs = new SongLibrary(paths.SongLibraryCache,
            () => [AppPaths.DefaultSongsFolder, .. foundSongFolders?.Invoke() ?? [], .. Settings.Machine.SongFolders], formats);
        Songs.Rescan();
        foreach (var support in Instruments.All) support.AddSongs(Songs);
        LearnIndex = new LearnIndex(paths.LearnIndexCache, Songs, Progress);
        Session = new SongSession(engine, () => Engine.Status, Settings.Session, decoders);
        SongTones = new SongTones(Settings, Tones, Session);
        Recording = new TakeRecording(Engine, Settings);
        Audition = new PartAudition(Engine, seat => seat >= 0 && seat < Settings.Roster.Seats.Count ? Settings.Roster.Seats[seat].Gear.Instrument.Kind : null);
        Notes = new NoteInputs(Settings, engine);
        Settings.Changed += OnSettingsChanged;
    }

    /// <summary>Settings that take effect by themselves, wherever they were changed (as the engine's levels do in <see cref="EngineSession"/>).</summary>
    private void OnSettingsChanged(MachineSettings previous)
    {
        var machine = Settings.Machine;
        if (machine.SongVolumeDb != previous.SongVolumeDb) Session.VolumeDb = machine.SongVolumeDb;
        if (!machine.SongFolders.SequenceEqual(previous.SongFolders)) Songs.Rescan();
    }

    public AppPaths Paths { get; }
    public SettingsStore Settings { get; }
    public EngineSession Engine { get; }
    public ToneService Tones { get; }
    /// <summary>What amp models and IRs are called on screen.</summary>
    public ResourceNames Resources { get; }
    /// <summary>What each profile has played and how well.</summary>
    public ProgressStore Progress { get; }

    /// <summary>
    /// Deletes a profile with what it has played and learnt (the last profile stays: false). Its id is free for the
    /// next new profile, which must not inherit the scores.
    /// </summary>
    public bool DeleteProfile(string id)
    {
        if (!Settings.RemoveProfile(id)) return false;
        Progress.Forget(id);
        return true;
    }
    /// <summary>The C# plugins on offer.</summary>
    public PluginLibrary Plugins { get; }
    /// <summary>The CLAP and VST3 plugins on offer.</summary>
    public NativePluginCatalog NativePlugins { get; }
    public SongLibrary Songs { get; }
    /// <summary>
    /// The songs made in code that are worth offering now: those with a part for a kind of instrument somebody has
    /// (a keyboard's demo only when there is a keyboard among the gears).
    /// </summary>
    public IEnumerable<LibraryEntry> BuiltInSongs() =>
        Songs.BuiltIn.Where(e => e.Parts.Any(p => Settings.Machine.Gears.Any(g => g.Instrument.Kind == p.Instrument.Kind)));

    /// <summary>What each song teaches: lessons' "In your songs" links.</summary>
    public LearnIndex LearnIndex { get; }
    /// <summary>The song being played.</summary>
    public SongSession Session { get; }
    /// <summary>The song's tones on the player's input while it plays (ADR 0014).</summary>
    public SongTones SongTones { get; }
    /// <summary>Recording the player's DI and processed sound into files.</summary>
    public TakeRecording Recording { get; }
    /// <summary>A part played by a synthesized guitar through a seat's tone (the song tones' Listen).</summary>
    public PartAudition Audition { get; }

    /// <summary>The note devices, and the notes of each seat that plays one (a keyboard).</summary>
    public NoteInputs Notes { get; }

    /// <summary>An editor for tone <paramref name="name"/> of the library (the Studio, a plugin's parameters).</summary>
    public ToneEditor EditTone(string name = "") => new(Tones, Engine.Engine, Paths) { Name = name };

    /// <summary>Note detection for seat <paramref name="seat"/> while the song plays (dispose it with the play screen).</summary>
    public PlayDetection Detection(int seat) =>
        new(Session, Settings.Player(seat), Instruments.Of(Settings.Roster.Seats, seat).Judge(this, seat), seat);

    /// <summary>
    /// Starts a detection take of <paramref name="detection"/>'s seat (what it hears, aligned to the chart) in the
    /// recording folder's "Takes" folder, named after the time and the song.
    /// </summary>
    public void StartTake(PlayDetection detection)
    {
        if (Session.Entry is not { } entry) return;
        var name = string.Concat($"{DateTime.Now:yyyy-MM-dd_HH-mm-ss} {entry.Title}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        detection.StartTake(Path.Combine(Settings.Machine.RecordingFolder, "Takes", name + ".wav"));
    }

    /// <summary>Reads a song of the library, off the UI thread. The result is the song, or why it couldn't be read.</summary>
    public SongLoad LoadSong(LibraryEntry entry) => SongLoad.Start(entry, Songs.Open);

    /// <summary>
    /// Reads a song of the library as its file has it, without the music the user added (for
    /// <see cref="SongSyncEditor"/>), off the UI thread.
    /// </summary>
    public SongLoad LoadChart(LibraryEntry entry) => SongLoad.Start(entry, Songs.OpenChart);

    /// <summary>
    /// Makes a loaded song the one being played. <paramref name="parts"/>: the track's name per player
    /// (<see cref="SettingsStore.Players"/>; missing or unknown: the part that profile played last, else the song's
    /// default for the gear). With no player there is one part, to watch. Remembered as the last song and, per profile, the part.
    /// </summary>
    public void OpenSong(LibraryEntry entry, Song song, IReadOnlyList<string?>? parts = null)
    {
        var players = Settings.Roster.Players;
        var summaries = song.Parts.ConvertAll(PartSummary.Of);
        var choices = new List<PartChoice>();
        for (var k = 0; k < Math.Max(1, players.Count) && song.Parts.Count > 0; k++)
        {
            var name = parts is not null && k < parts.Count ? parts[k] : null;
            var index = name is null ? -1 : song.Parts.FindIndex(t => t.Name == name);
            if (index < 0) index = DefaultPart(entry, summaries, k);
            choices.Add(new PartChoice(index, Instruments.PlayedBy(Settings, k, song.Parts[index], PartKey.Of(entry, song.Parts[index]))));
        }
        Session.Open(entry, song, choices);
        Settings.Set(Settings.Machine with { LastSong = entry.Key });
        for (var k = 0; k < players.Count && k < Session.Parts.Count; k++)
        {
            var profile = players[k];
            var track = Session.Parts[k].Part.Name;
            if (profile.Parts.TryGetValue(entry.Key, out var had) && had == track) continue;
            Settings.Set(profile with { Parts = new Dictionary<string, string>(profile.Parts) { [entry.Key] = track } });
        }
    }

    /// <summary>
    /// The part player k starts on for a song: what its profile played last, else the default of its gear's kind of
    /// instrument (<see cref="InstrumentSupport.DefaultPart"/>). −1 without tracks.
    /// </summary>
    public int DefaultPart(LibraryEntry entry, IReadOnlyList<PartSummary> parts, int seat)
    {
        var seats = Settings.Roster.Seats;
        var players = Settings.Roster.Players;
        if (seat < players.Count && players[seat].Parts.TryGetValue(entry.Key, out var last))
            for (var i = 0; i < parts.Count; i++) if (parts[i].Name == last) return i;
        // (Nobody sits there: someone watching sees what a guitar would play.)
        return seat < seats.Count ? Instruments.Of(seats[seat].Gear).DefaultPart(seats[seat].Gear, parts) : Watching.DefaultPart(Watching.NewGear(Music.Instrument.Guitar), parts);
    }

    private static readonly InstrumentSupport Watching = Instruments.Of(Music.InstrumentKind.Guitar);
    private readonly HashSet<string> _skippedTunings = [];

    /// <summary>
    /// The seats that should tune before the open song starts (docs/flows.md): those whose gear last passed another
    /// tuning than its part needs. Empty when none, when the audio is off, or when the user turned this off.
    /// </summary>
    public List<TuneUp> TuneUpsNeeded()
    {
        var list = new List<TuneUp>();
        if (!Settings.Machine.TunerBeforeSongs || !Engine.IsRunning) return list;
        var parts = Session.Parts;
        foreach (var seat in Settings.Roster.Seats)
        {
            if (seat.Index >= parts.Count) break;
            if (Instruments.Of(seat.Gear).TuneUp(seat, parts[seat.Index].Part) is { } need && !_skippedTunings.Contains(need.Key)) list.Add(need);
        }
        return list;
    }

    /// <summary>A seat's tune-up is over: passed (the gear is in that tuning from now on) or skipped (not asked again until a restart).</summary>
    public void TunedUp(TuneUp need, bool passed)
    {
        if (passed) Settings.MarkTuned(need.Gear, need.Instrument, need.Strings, need.Cents);
        else _skippedTunings.Add(need.Key);
    }

    /// <summary>The Play screen starts: the seats stay as they are until it ends (plugging in mid-song must not restart the audio).</summary>
    public void BeginPlay() => Settings.Roster.SeatsFrozen = true;

    /// <summary>
    /// The song is left: what everyone played goes into their progress (<paramref name="results"/>: per seat, null
    /// where nothing was judged), the gears' own tones come back, and the song is closed.
    /// </summary>
    public void EndPlay(IReadOnlyList<NoteResults?> results)
    {
        if (Session is { Song: { } song, Entry: { } entry })
        {
            for (var k = 0; k < results.Count && k < Settings.Roster.Players.Count && k < Session.Parts.Count; k++)
                if (results[k] is { } r) Progress.Record(Settings.Roster.Players[k].Id, PartKey.Of(entry, Session.Parts[k].Part), song, r, DateTime.Now);
        }

        Session.Clock?.Pause();
        SongTones.Release(); // back to the gears' own tones in the menus
        Session.Speed = 1;
        Session.Close();
        Settings.Roster.SeatsFrozen = false;
    }

    /// <summary>Once, when the UI is up: levels and tones into the engine, and audio on if the settings say so.</summary>
    public void Start()
    {
        Engine.ApplyLevels();
        Tones.ApplyAll();
        Engine.RefreshDevices();
        if (Settings.Machine.AutoStart && Settings.Machine.IsConfigured) Engine.Start();
    }

    /// <summary>Every frame, drawn or not: engine status, plugin upkeep, auditions, saving settings.</summary>
    public void Update()
    {
        Notes.Update(); // first: what was played since the last frame is judged and drawn in this one
        Engine.Update();
        SongTones.Update();
        Audition.Update();
        Recording.Update();
        Tones.Update(Engine.Status.SampleRate);
        Settings.SaveIfDue();
    }

    public void Dispose()
    {
        Notes.Dispose();
        Recording.Dispose();
        Audition.Dispose();
        Session.Dispose();
        Tones.Chains.Native.FlushStates(); // the newest plugin states into the tones
        Settings.Flush();
        Engine.Stop();
        Tones.Dispose();
        Plugins.Dispose();
        Engine.Engine.Dispose();
    }
}
