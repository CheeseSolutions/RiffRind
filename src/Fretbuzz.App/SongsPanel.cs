using System.Numerics;
using Fretbuzz.Analysis;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Audio;
using Fretbuzz.Songs.Library;
using Fretbuzz.Songs.Rocksmith;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// The song library (M7): folders, scan, the list, and a detail view of an imported song (tracks, tunings, sections,
/// audio check). Playing songs comes with M8.
/// </summary>
internal sealed class SongsPanel
{
    private readonly Func<Settings> _settings;
    private readonly Action<Settings> _change;
    private readonly SongLibrary _library;
    private string _filter = "";
    private string _newFolder = "";
    private string? _message;
    private LibraryEntry? _selected;
    private Task<(Song? Song, string? Error)>? _loading;
    private Song? _song;
    private string? _songError;
    private Task<string>? _audioCheck;
    private volatile bool _scanned;

    public static string DefaultFolder => Path.Combine(Settings.DefaultRecordFolder, "Songs");

    /// <summary>Rocksmith 2014's DLC folder in a Steam install, if there is one.</summary>
    public static IEnumerable<string> RocksmithFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var steam = OperatingSystem.IsWindows()
            ? [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")]
            : new[] { Path.Combine(home, ".local/share/Steam"), Path.Combine(home, ".steam/steam"), Path.Combine(home, ".var/app/com.valvesoftware.Steam/.local/share/Steam") };
        return steam.Select(s => Path.Combine(s, "steamapps", "common", "Rocksmith2014", "dlc")).Where(Directory.Exists).Distinct();
    }

    public SongsPanel(Func<Settings> settings, Action<Settings> change)
    {
        _settings = settings;
        _change = change;
        _library = new SongLibrary(Path.Combine(Path.GetDirectoryName(Settings.DefaultPath)!, "library.json"), Folders);
        _library.Scanned += () => _scanned = true;
        _library.Rescan(Keys);
    }

    private IReadOnlyList<string> Folders() => [DefaultFolder, .. RocksmithFolders(), .. _settings().SongFolders];

    private static (RocksmithKeys? Keys, string? Error) Keys()
    {
        var keys = RocksmithKeys.Load(RocksmithKeys.DefaultPath, out var error);
        return (keys, error);
    }

    public void Draw()
    {
        if (_scanned) { _scanned = false; _selected = _selected is null ? null : _library.Songs.FirstOrDefault(s => s.Key == _selected.Key); }
        DrawFolders();
        ImGui.Separator();
        var songs = _library.Songs;
        ImGui.SetNextItemWidth(260);
        ImGui.InputTextWithHint("##filter", "search title, artist, album", ref _filter, 128);
        ImGui.SameLine();
        if (_library.Scanning)
        {
            var (done, total) = _library.Progress;
            ImGui.TextDisabled($"Scanning {done}/{total}...");
        }
        else
        {
            if (ImGui.Button("Rescan")) _library.Rescan(Keys, full: ImGui.GetIO().KeyShift);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Imports new and changed files (Shift: everything again).");
            ImGui.SameLine();
            ImGui.TextDisabled($"{songs.Count} songs");
        }
        if (_message is not null) ImGui.TextColored(new Vector4(1, 0.6f, 0.3f, 1), _message);

        var shown = songs.Where(s => _filter.Length == 0 || s.Title.Contains(_filter, StringComparison.OrdinalIgnoreCase)
            || s.Artist.Contains(_filter, StringComparison.OrdinalIgnoreCase) || s.Album.Contains(_filter, StringComparison.OrdinalIgnoreCase)).ToList();
        var height = _selected is null ? -ErrorsHeight() : ImGui.GetContentRegionAvail().Y * 0.45f;
        if (ImGui.BeginTable("songs", 6, ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable, new Vector2(0, height)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Artist");
            ImGui.TableSetupColumn("Title");
            ImGui.TableSetupColumn("Length", ImGuiTableColumnFlags.WidthFixed, 50);
            ImGui.TableSetupColumn("Parts");
            ImGui.TableSetupColumn("Format", ImGuiTableColumnFlags.WidthFixed, 80);
            ImGui.TableSetupColumn("Audio", ImGuiTableColumnFlags.WidthFixed, 40);
            ImGui.TableHeadersRow();
            foreach (var s in shown)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (ImGui.Selectable($"{s.Artist}##{s.Key}", _selected?.Key == s.Key, ImGuiSelectableFlags.SpanAllColumns)) Select(s);
                ImGui.TableNextColumn(); ImGui.TextUnformatted(s.Title);
                ImGui.TableNextColumn(); ImGui.TextUnformatted(Time(s.Length));
                ImGui.TableNextColumn(); ImGui.TextUnformatted(string.Join(", ", s.Tracks.Select(t => $"{t.Name} ({TuningName(t.Instrument, t.Tuning)})")));
                ImGui.TableNextColumn(); ImGui.TextUnformatted(s.Format);
                ImGui.TableNextColumn(); ImGui.TextUnformatted(s.HasAudio ? "yes" : "");
            }
            ImGui.EndTable();
        }
        if (_selected is not null) DrawDetails();
        DrawErrors();
    }

    private float ErrorsHeight() => _library.Errors.Count > 0 ? ImGui.GetFrameHeightWithSpacing() * 2 : 0;

    private void DrawFolders()
    {
        if (!ImGui.CollapsingHeader("Song folders")) return;
        ImGui.TextDisabled("Rocksmith archives (.psarc), CDLC XML folders, Guitar Pro (.gp3-.gp, .gpx), MusicXML, RB3 Pro Guitar (notes.mid).");
        ImGui.TextUnformatted(DefaultFolder);
        ImGui.SameLine();
        if (ImGui.SmallButton("Open"))
        {
            Directory.CreateDirectory(DefaultFolder);
            _message = Shell.OpenFolder(DefaultFolder);
        }
        foreach (var f in RocksmithFolders()) ImGui.TextUnformatted($"{f}  (Rocksmith 2014)");
        var folders = _settings().SongFolders;
        for (var i = 0; i < folders.Count; i++)
        {
            ImGui.PushID(i);
            ImGui.TextUnformatted(folders[i]);
            if (!Directory.Exists(folders[i])) { ImGui.SameLine(); ImGui.TextColored(new Vector4(1, 0.5f, 0.3f, 1), "(missing)"); }
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove"))
            {
                _change(_settings() with { SongFolders = [.. folders.Where((_, k) => k != i)] });
                ImGui.PopID();
                return;
            }
            ImGui.PopID();
        }
        ImGui.SetNextItemWidth(360);
        ImGui.InputTextWithHint("##newfolder", "another folder (path)", ref _newFolder, 512);
        ImGui.SameLine();
        if (ImGui.Button("Add") && _newFolder.Trim().Length > 0)
        {
            var folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables(_newFolder.Trim().Replace("~", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
            if (!Directory.Exists(folder)) _message = $"{folder} doesn't exist";
            else
            {
                _change(_settings() with { SongFolders = [.. folders.Append(folder).Distinct()] });
                _newFolder = "";
                _message = null;
                _library.Rescan(Keys);
            }
        }

        var keys = RocksmithKeys.Load(RocksmithKeys.DefaultPath, out var error);
        if (keys is not null) ImGui.TextDisabled($"Rocksmith keys: {RocksmithKeys.DefaultPath}{(keys.SngMac is null ? " (no Mac key)" : "")}");
        else ImGui.TextWrapped($"Rocksmith keys missing: {error}");
        ImGui.Spacing();
    }

    private void Select(LibraryEntry entry)
    {
        _selected = entry;
        _song = null;
        _songError = null;
        _audioCheck = null;
        var keys = Keys().Keys;
        _loading = Task.Run<(Song?, string?)>(() =>
        {
            try { return (SongLibrary.Open(entry, keys), null); }
            catch (Exception e) when (e is not OutOfMemoryException) { return (null, e.Message); }
        });
    }

    private void DrawDetails()
    {
        ImGui.Separator();
        if (_loading is { IsCompleted: true } done)
        {
            (_song, _songError) = done.Result;
            _loading = null;
        }
        var e = _selected!;
        ImGui.TextUnformatted($"{e.Artist} - {e.Title}");
        ImGui.TextDisabled($"{e.Album}{(e.Year > 0 ? $" ({e.Year})" : "")} · {e.Format} · {Path.GetFileName(e.Path)}");
        foreach (var w in e.Warnings) ImGui.TextColored(new Vector4(1, 0.7f, 0.3f, 1), w);
        if (_loading is not null) { ImGui.TextDisabled("Loading..."); return; }
        if (_songError is not null) { ImGui.TextColored(new Vector4(1, 0.4f, 0.3f, 1), _songError); return; }
        if (_song is not { } song) return;

        if (ImGui.BeginChild("details", new Vector2(0, -ErrorsHeight())))
        {
            var tempo = song.Tempos.Count == 0 ? "" : song.Tempos.Count == 1 ? $"{song.Tempos[0].Bpm:0.#} BPM" : $"{song.Tempos.Min(t => t.Bpm):0}-{song.Tempos.Max(t => t.Bpm):0} BPM";
            var meter = song.TimeSignatures.Count > 0 ? $"{song.TimeSignatures[0].Numerator}/{song.TimeSignatures[0].Denominator}" : "";
            ImGui.TextUnformatted($"{Time(song.Length)} · {tempo} · {meter} · {song.Beats.Count(b => b.IsDownbeat)} bars");
            if (song.Sections.Count > 0) ImGui.TextWrapped("Sections: " + string.Join(", ", song.Sections.Select(s => $"{s.Name} {Time(s.Start)}")));
            foreach (var t in song.Tracks)
            {
                ImGui.Spacing();
                var tags = new List<string> { t.Role.ToString(), $"{t.StringCount} strings", TuningName(t.Instrument, t.Tuning) };
                if (t.Capo > 0) tags.Add($"capo {t.Capo}");
                if (t.CentOffset != 0) tags.Add($"{t.CentOffset:+0;-0} cents");
                if (t.IsAlternate) tags.Add("alternate");
                ImGui.TextUnformatted($"{t.Name}: {string.Join(", ", tags)}");
                var techniques = Enum.GetValues<Technique>().Where(x => x is not Technique.None and not Technique.ChordNote)
                    .Select(x => (x, n: t.Notes.Count(n => n.Has(x)))).Where(x => x.n > 0).Select(x => $"{x.x} {x.n}");
                ImGui.TextDisabled($"  {t.Notes.Count} notes, {t.Chords.Count} chords, {t.Shapes.Count} shapes, {t.Notes.Count(n => n.MaxBend > 0)} bends"
                                   + (t.Levels.Count > 0 ? $", {t.Levels.Count} difficulty levels" : ""));
                ImGui.TextWrapped("  " + string.Join(", ", techniques));
            }
            ImGui.Spacing();
            if (song.Audio is { } audio)
            {
                if (_audioCheck is null && ImGui.Button("Check audio")) _audioCheck = Task.Run(() => CheckAudio(audio));
                else if (_audioCheck is { IsCompleted: false }) ImGui.TextDisabled("Decoding...");
                else if (_audioCheck is { } check) ImGui.TextWrapped(check.Result);
            }
            else ImGui.TextDisabled("No audio");
        }
        ImGui.EndChild();
    }

    /// <summary>Opens and decodes the whole audio once (for verifying the import, until M8 plays it).</summary>
    private static string CheckAudio(SongAudio audio)
    {
        try
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            using var reader = AudioReader.Open(audio);
            var buffer = new float[8192 * reader.Channels];
            long frames = 0;
            var peak = 0f;
            int n;
            while ((n = reader.Read(buffer)) > 0)
            {
                frames += n;
                for (var i = 0; i < n * reader.Channels; i++) peak = Math.Max(peak, Math.Abs(buffer[i]));
            }
            return $"Audio OK: {audio.Format}, {reader.Channels} ch, {reader.SampleRate} Hz, {Time((double)frames / reader.SampleRate)}, " +
                   $"peak {20 * Math.Log10(Math.Max(peak, 1e-9)):0.0} dBFS, decoded in {started.Elapsed.TotalSeconds:0.0} s";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return $"Audio failed: {e.Message}"; }
    }

    private void DrawErrors()
    {
        var errors = _library.Errors;
        if (errors.Count == 0) return;
        if (!ImGui.TreeNode($"{errors.Count} file(s) couldn't be imported###errors")) return;
        foreach (var e in errors)
            ImGui.TextColored(e.NeedsKeys ? new Vector4(0.8f, 0.8f, 0.5f, 1) : new Vector4(1, 0.5f, 0.3f, 1), $"{Path.GetFileName(e.Path)}: {e.Message}");
        ImGui.TreePop();
    }

    private static string Time(double seconds) => seconds <= 0 ? "" : $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    /// <summary>"Drop D", "Eb standard"... from the presets, else the notes.</summary>
    internal static string TuningName(Instrument instrument, int[] tuning)
    {
        var preset = TuningPresets.All.FirstOrDefault(p => p.Instrument == instrument && p.Strings.AsSpan().SequenceEqual(tuning));
        if (preset is not null) return preset.Name;
        return string.Join(' ', tuning.Select(n => Notes.Name(n)));
    }
}
