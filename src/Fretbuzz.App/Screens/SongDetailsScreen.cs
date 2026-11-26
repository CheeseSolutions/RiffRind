using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// What a song holds: length, tempo, sections, and for every part its tuning, what it asks of the player (notes,
/// chords, bends, techniques) and the tones it names. Opened from the song list (the song is read in the background
/// first) and from the pause menu (the song being played). The lines are a list, so the keyboard and the guitar
/// scroll them; they are built once, and again when the width changes.
/// </summary>
internal sealed class SongDetailsScreen : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Back, "ui.hint.back")];

    private readonly ShellContext _shell;
    private readonly LibraryEntry _entry;
    private readonly string _title, _subtitle;
    private Task<(Song? Song, string? Error)>? _loading;
    private Song? _song;
    private string? _error;
    private readonly List<(string Text, bool Heading)> _lines = [];
    private float _linesWidth = -1;
    private int _selected;

    /// <param name="loading">The song being read (<see cref="Fretbuzz.AppCore.AppHost.LoadSong"/>).</param>
    public SongDetailsScreen(ShellContext shell, LibraryEntry entry, Task<(Song? Song, string? Error)> loading) : this(shell, entry) => _loading = loading;

    /// <param name="song">The song, already read.</param>
    public SongDetailsScreen(ShellContext shell, LibraryEntry entry, Song song) : this(shell, entry) => _song = song;

    private SongDetailsScreen(ShellContext shell, LibraryEntry entry)
    {
        _shell = shell;
        _entry = entry;
        _title = entry.Artist.Length > 0 ? $"{entry.Artist} – {entry.Title}" : entry.Title;
        var album = entry.Album.Length == 0 ? "" : entry.Year > 0 ? $"{entry.Album} ({entry.Year}) · " : $"{entry.Album} · ";
        _subtitle = $"{album}{entry.Format} · {Path.GetFileName(entry.Path)}";
    }

    private string T(string key) => _shell.T(key);

    public void Draw(Ui.Ui ui, bool active)
    {
        if (_loading is { IsCompleted: true } done)
        {
            (_song, _error) = done.Result;
            _loading = null;
        }
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(900, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(_title, TextStyle.Title);
        ui.Label(_subtitle, TextStyle.Small, dim: true);
        ui.Space(4);
        if (_song is { } song)
        {
            var theme = ui.Theme;
            var textWidth = width - theme.ScrollbarWidth - 2 * theme.Padding - 2 * theme.Gap;
            if (textWidth != _linesWidth) Build(ui, song, _linesWidth = textWidth);
            ui.FocusByDefault();
            var range = ui.BeginList("details", _lines.Count, ref _selected, ui.Remaining, theme.BodySize * 1.7f);
            for (var i = range.First; i < range.End; i++)
            {
                ui.ListRow(i, out var row);
                var (text, heading) = _lines[i];
                ui.TextIn(row, text, heading ? theme.Accent : theme.Text);
            }
            ui.EndList();
        }
        else if (_error is not null) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), $"{T("songs.failed")}: {_error}", ui.Theme.Bad);
        else ui.Label(T("songs.loading"), dim: true);
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && (ui.Back() || ui.Input.Take(NavAction.Confirm))) _shell.Screens.Pop();
    }

    private static string Time(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    private void Build(Ui.Ui ui, Song song, float width)
    {
        _lines.Clear();
        void Heading(string text) => _lines.Add((text, true));
        void Line(string text) => _lines.Add((text, false));
        // Items joined with commas, on as many lines as the width needs.
        void Wrapped(string indent, IEnumerable<string> items)
        {
            var line = indent;
            foreach (var item in items)
            {
                var next = line.Length == indent.Length ? line + item : $"{line}, {item}";
                if (line.Length > indent.Length && ui.TextWidth(next) > width)
                {
                    Line(line + ",");
                    next = indent + item;
                }
                line = next;
            }
            if (line.Length > indent.Length) Line(line);
        }

        Heading(T("songdetails.song"));
        var tempo = song.Tempos.Count == 0 ? "" : song.Tempos.Count == 1 ? $"{song.Tempos[0].Bpm:0.#} BPM"
            : $"{song.Tempos.Min(t => t.Bpm):0}–{song.Tempos.Max(t => t.Bpm):0} BPM";
        var meter = song.TimeSignatures.Count > 0 ? $"{song.TimeSignatures[0].Numerator}/{song.TimeSignatures[0].Denominator}" : "";
        var bars = song.Beats.Count(b => b.IsDownbeat);
        string[] facts = [Time(song.Length), tempo, meter, bars > 0 ? $"{bars} {T("songdetails.bars")}" : "", T(song.Audio is null ? "songs.noaudio" : song.Audio.Added ? "songdetails.audio.added" : "songdetails.audio")];
        Line(string.Join(" · ", facts.Where(f => f.Length > 0)));
        var keys = SongKeys.Find(song);
        if (keys.Song is { } key)
        {
            // The key, and where sections leave it.
            var changes = keys.Sections.Select((k, i) => (Key: k, Index: i))
                .Where(x => x.Key is { } k && k != key && (x.Index == 0 || keys.Sections[x.Index - 1] != k))
                .Select(x => $"{x.Key!.Value.Name()} {T("songdetails.keyin")} {song.Sections[x.Index].Name} {Time(song.Sections[x.Index].Start)}");
            Wrapped($"{T("songdetails.key")}: {key.Name()}; ", changes.DefaultIfEmpty(T("songdetails.nokeychange")));
        }
        foreach (var warning in _entry.Warnings) Line(warning);

        if (song.Sections.Count > 0)
        {
            Heading($"{T("songdetails.sections")} ({song.Sections.Count})");
            Wrapped("", song.Sections.Select(s => $"{s.Name} {Time(s.Start)}"));
        }

        foreach (var t in song.Tracks)
        {
            Heading($"{t.Name} · {SongSources.TuningName(t.Instrument, t.Tuning)}");
            var tags = new List<string> { t.Role.ToString(), $"{t.StringCount} {T("songdetails.strings")}" };
            if (t.Capo > 0) tags.Add($"{T("songdetails.capo")} {t.Capo}");
            if (t.CentOffset != 0) tags.Add($"{t.CentOffset:+0;-0} cents");
            if (t.IsAlternate) tags.Add(T("songdetails.alternate"));
            Line(string.Join(" · ", tags));
            var bends = t.Notes.Count(n => n.MaxBend > 0);
            Line($"{t.Notes.Count} {T("songdetails.notes")} · {t.Chords.Count} {T("songdetails.chords")} · {t.Shapes.Count} {T("songdetails.shapes")}"
                 + (bends > 0 ? $" · {bends} {T("songdetails.bends")}" : "") + (t.Levels.Count > 0 ? $" · {t.Levels.Count} {T("songdetails.levels")}" : ""));
            Wrapped("", Enum.GetValues<Technique>().Where(x => x is not Technique.None and not Technique.ChordNote)
                .Select(x => (Technique: x, Count: t.Notes.Count(n => n.Has(x)))).Where(x => x.Count > 0).Select(x => $"{x.Technique} {x.Count}"));
            if (t.ToneNames.Count > 0) Wrapped($"{T("songdetails.tones")}: ", t.ToneNames);
            Theory(new ChartTheory(song, t, keys), song);
        }
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _lines.Count - 1));

        // Per section the part's chords and the scales of its single-note passages; a section that plays what an
        // earlier one of the same name played isn't listed again.
        void Theory(ChartTheory theory, Song song)
        {
            var seen = new HashSet<string>();
            for (var i = 0; i < song.Sections.Count; i++)
            {
                var section = song.Sections[i];
                var next = i + 1 < song.Sections.Count ? song.Sections[i + 1].Start : double.MaxValue;
                var scales = theory.Phrases.Where(p => p.Start >= section.Start - 1e-6 && p.Start < next).Select(p => p.Name).Distinct().ToList();
                if (theory.Progressions[i].Length == 0 && scales.Count == 0) continue;
                List<string> items = theory.Progressions[i].Length > 0 ? [theory.Progressions[i], .. scales] : scales;
                if (!seen.Add(section.Name + "|" + string.Join("|", items))) continue;
                Wrapped($"  {section.Name}: ", items);
            }
        }
    }
}
