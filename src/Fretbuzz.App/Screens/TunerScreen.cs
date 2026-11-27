using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// One seat's tuner as it is drawn (M2): the note, a needle and a strobe band, and the strings of the tuning, which
/// can be locked. Drawn into the current panel; the screens around it are <see cref="TunerScreen"/> (all seats side
/// by side) and <see cref="TuneUpScreen"/> (before a song).
/// </summary>
internal sealed class TunerPanel : IDisposable
{
    private static readonly string[] NeedleLabels = ["-50", "-25", "0", "+25", "+50"];
    /// <summary>Before a song a string counts as tuned within this many cents, held for a moment.</summary>
    private const double PassCents = 4, PassSeconds = 0.3;
    private const float DiagramHeight = 170, DiagramWidth = 190;

    private readonly ShellContext _shell;
    private readonly TunerSession _tuner;
    private readonly ChordListener _chords;
    private string _chordSeen = "", _chordLine = "";
    private ChordSymbol? _chordShown;
    private Tuning? _chordTuning;
    private IReadOnlyList<ChordFingering> _fingerings = [];
    private double _strobe, _pulse;
    private Tuning? _tuningSeen;
    private string[] _stringNames = [];
    private float[] _held = [];
    private bool[] _done = [];

    public TunerPanel(ShellContext shell, int seat)
    {
        _shell = shell;
        _tuner = new TunerSession(shell.App.Engine, shell.App.Settings, seat);
        _chords = new ChordListener(shell.App.Engine, shell.App.Settings, seat);
    }

    public TunerSession Tuner => _tuner;
    public int Seat => _tuner.Seat;
    /// <summary>Tick the strings off as they are heard in tune (before a song).</summary>
    public bool Checking { get; set; }
    /// <summary>Every string was heard in tune.</summary>
    public bool Passed => Checking && _done.Length > 0 && Array.TrueForAll(_done, d => d);

    private string T(string key) => _shell.T(key);

    public void Dispose()
    {
        _tuner.Dispose();
        _chords.Dispose();
    }

    public void Draw(Ui.Ui ui)
    {
        _tuner.Active = true;
        _tuner.Update();
        var tuning = _tuner.Tuning;
        if (!ReferenceEquals(tuning, _tuningSeen))
        {
            _tuningSeen = tuning;
            var flats = tuning.PrefersFlats;
            _stringNames = [.. tuning.Strings.Select(n => Notes.Name(n, flats, signs: true))];
            _held = new float[tuning.StringCount];
            _done = new bool[tuning.StringCount];
            if (_tuner.LockedString >= tuning.StringCount) _tuner.LockedString = null;
        }
        var theme = ui.Theme;
        var cents = _tuner.Cents;
        if (Checking && _tuner.Live && _tuner.String is { } heard && heard < _held.Length)
        {
            _held[heard] = Math.Abs(cents) <= PassCents ? _held[heard] + _shell.Dt : 0;
            if (_held[heard] >= PassSeconds) _done[heard] = true;
        }
        var color = !_tuner.Live ? theme.TextDisabled : Math.Abs(cents) <= TunerSession.InTuneCents ? theme.Good : Math.Abs(cents) <= 5 ? theme.Warn : theme.Bad;
        DrawReadout(ui, ui.Reserve(104), tuning, _tuner.Chromatic, color);
        DrawNeedle(ui, ui.Reserve(56), _tuner.Live, cents, color);
        DrawStrobe(ui, ui.Reserve(36), _tuner.Live && _tuner.Reading.Refined, cents);
        ui.Space(6);
        DrawGuitar(ui, tuning, color);
        if (!_tuner.Chromatic) DrawStrings(ui, tuning);
        if (Checking) return;
        // Strum a chord: a best guess at its name.
        _chords.Flats = tuning.PrefersFlats;
        _chords.Update();
        if (_chords.Chord != _chordSeen)
        {
            _chordSeen = _chords.Chord;
            if (_chordSeen.Length > 0) _chordLine = $"{T("tuner.chord")}  {_chordSeen}";
            else if (_chordShown is null) _chordLine = T("tuner.chord.none");
        }
        // How it is fingered in this tuning. The last chord stays to be looked at after it has rung out.
        if (_chords.Heard is { } chord && (chord != _chordShown || !ReferenceEquals(tuning, _chordTuning)))
        {
            _chordShown = chord;
            _chordTuning = tuning;
            _fingerings = ChordFingerings.For(chord, tuning);
        }
        var sounding = _chordSeen.Length > 0;
        ui.TextIn(ui.Reserve(theme.HeadingSize * 1.5f), _chordLine, sounding ? theme.Text : theme.TextDisabled, _chordShown is null ? TextStyle.Small : TextStyle.Heading);
        if (_chordShown is null) return;
        if (_fingerings.Count == 0)
        {
            ui.Label(T("tuner.chord.nofingering"), TextStyle.Small, dim: true);
            return;
        }
        var row = ui.Reserve(DiagramHeight);
        var width = Math.Min(DiagramWidth, row.W / _fingerings.Count);
        var mirrored = _shell.App.Settings.ProfileOf(Seat).View.LeftHanded;
        ui.BeginDisabled(!sounding);
        for (var i = 0; i < _fingerings.Count; i++)
            ui.ChordDiagram(new RectF(row.X + i * width, row.Y, width, row.H).Inset(6, 0), default, _fingerings[i].Frets, _fingerings[i].Fingers, mirrored);
        ui.EndDisabled();
    }

    private void DrawReadout(Ui.Ui ui, RectF area, Tuning tuning, bool chromatic, Vector4 color)
    {
        var theme = ui.Theme;
        var reading = _tuner.Reading;
        var flats = !chromatic && tuning.PrefersFlats;
        var r = ui.Px(area);
        var px = MathF.Round(84 * ui.Unit);
        ui.Draw.Text(reading.HasPitch ? Notes.PitchClass(_tuner.TargetMidi, flats, signs: true) : "--", r.X, MathF.Round(r.CenterY - px * 0.62f), px, color, 1);
        var side = new RectF(area.X + 130, area.Y, area.W - 130, area.H);
        if (!reading.HasPitch)
        {
            ui.TextIn(side with { Y = side.Y + 22, H = 28 }, T("tuner.play"), theme.TextDim);
            if (reading.Rms is > 0 and < 0.003) ui.TextIn(side with { Y = side.Y + 50, H = 22 }, T("tuner.quiet"), theme.TextDim, TextStyle.Small);
            return;
        }
        Span<char> text = stackalloc char[64];
        var n = 0;
        if (_tuner.String is { } s) text.TryWrite($"{Notes.Name(_tuner.TargetMidi, flats, signs: true)}  ·  {T("tuner.string")} {tuning.StringCount - s} / {tuning.StringCount}", out n);
        else text.TryWrite($"{Notes.Name(_tuner.TargetMidi, flats, signs: true)}", out n);
        ui.TextIn(side with { Y = side.Y + 6, H = 26 }, text[..n], color);
        text.TryWrite($"{_tuner.Cents:+0.0;-0.0;0.0} cents", out n);
        ui.TextIn(side with { Y = side.Y + 34, H = 34 }, text[..n], color, TextStyle.Heading);
        text.TryWrite($"{reading.Frequency:F2} Hz{(reading.Refined ? "" : "  (settling)")}", out n);
        ui.TextIn(side with { Y = side.Y + 72, H = 22 }, text[..n], theme.TextDim, TextStyle.Small);
    }

    /// <summary>A needle on a ±50 cent scale, with the in-tune zone in the middle.</summary>
    private static void DrawNeedle(Ui.Ui ui, RectF r, bool live, double cents, Vector4 color)
    {
        var theme = ui.Theme;
        float X(double c) => r.X + (float)(r.W * (Math.Clamp(c, -50, 50) + 50) / 100);
        ui.Draw.Rect(ui.Px(r), theme.Inset, theme.Radius * ui.Unit);
        var zone = X(-TunerSession.InTuneCents);
        ui.Draw.Rect(ui.Px(new RectF(zone, r.Y, Math.Max(2, X(TunerSession.InTuneCents) - zone), r.H)), theme.Good with { W = 0.3f });
        for (var c = -50; c <= 50; c += 5)
        {
            var length = c % 25 == 0 ? 18 : c % 10 == 0 ? 12 : 7;
            var thick = c == 0 ? 2f : 1f;
            ui.Draw.Rect(ui.Px(new RectF(X(c) - thick / 2, r.Bottom - length, thick, length)), theme.TextDisabled);
            if (c % 25 != 0) continue;
            var label = new RectF(Math.Clamp(X(c) - 20, r.X + 4, r.Right - 44), r.Y + 4, 40, 16);
            ui.TextIn(label, NeedleLabels[(c + 50) / 25], theme.TextDisabled, TextStyle.Small, c == -50 ? Align.Left : c == 50 ? Align.Right : Align.Center);
        }
        if (!live) return;
        ui.Draw.Rect(ui.Px(new RectF(X(cents) - 2, r.Y + 2, 4, r.H - 4)), color, 2 * ui.Unit);
    }

    /// <summary>
    /// The strobe: stripes drift right when sharp and left when flat, faster the further off, and stand still when
    /// in tune. Stopping the drift tunes to a fraction of a cent.
    /// </summary>
    private void DrawStrobe(Ui.Ui ui, RectF r, bool live, double cents)
    {
        const float stripe = 24;
        var theme = ui.Theme;
        if (live) _strobe = (_strobe + Math.Clamp(cents, -50, 50) * 12 * _shell.Dt) % (2 * stripe);
        if (_strobe < 0) _strobe += 2 * stripe;
        ui.Draw.Rect(ui.Px(r), theme.Inset, theme.Radius * ui.Unit);
        var color = !live ? theme.Control : Math.Abs(cents) <= TunerSession.InTuneCents ? theme.Good : theme.Warn;
        ui.Draw.PushClip(ui.Px(r));
        for (var x = r.X - 2 * stripe + (float)_strobe; x < r.Right; x += 2 * stripe)
            ui.Draw.Rect(ui.Px(new RectF(x, r.Y, stripe, r.H)), color with { W = 0.8f });
        ui.Draw.PopClip();
    }

    /// <summary>
    /// The neck with the string to tune lit and glowing while it sounds, an arrow at its peg saying which way to
    /// turn it (a tick when in tune), ticks on the strings already in tune before a song. Chromatic, the places on
    /// the neck where the heard note is.
    /// </summary>
    private void DrawGuitar(Ui.Ui ui, Tuning tuning, Vector4 color)
    {
        var theme = ui.Theme;
        var n = tuning.StringCount;
        var view = _shell.App.Settings.ProfileOf(Seat).View;
        var chromatic = _tuner.Chromatic;
        var live = _tuner.Live;
        var height = Ui.Ui.FretboardHeight(n);
        // Before a song there is no scrolling: the neck gives up height so the string buttons still fit.
        if (Checking) height = Math.Clamp(ui.Remaining - theme.RowHeight - theme.BodySize * 1.5f - 3 * theme.Gap, 16 * n, height);
        var area = ui.Reserve(height);
        var neck = ui.Fretboard(area.Inset(4, 6), n, chromatic ? 12 : 5, view.LeftHanded, view.LowStringOnTop);
        // The string to tune: the locked one, else the one heard, else (before a song) the next still out of tune.
        int? active = chromatic ? null : _tuner.LockedString ?? (live ? _tuner.String : null);
        if (active is null && Checking && !chromatic) active = Array.IndexOf(_done, false) is var next and >= 0 ? next : null;
        var ringing = live ? (float)Math.Clamp(_tuner.Reading.Rms / 0.08, 0, 1) : 0;
        var heard = live && _tuner.String == active;
        // Not sounding yet: the string to play breathes, asking to be plucked.
        _pulse = (_pulse + _shell.Dt) % 1.6;
        var waiting = 0.5f + 0.5f * MathF.Sin((float)(_pulse / 1.6 * 2 * Math.PI));
        for (var i = 0; i < n; i++)
        {
            var c = theme.Strings.Color(i, n);
            if (i == active) ui.FretboardString(neck, i, c, 1, heard ? ringing : waiting * 0.6f);
            else ui.FretboardString(neck, i, active is null ? c : c with { W = 0.5f });
        }
        for (var i = 0; i < n; i++)
        {
            ReadOnlySpan<char> mark = default;
            var markColor = color;
            if (i == active && heard)
                mark = Math.Abs(_tuner.Cents) <= TunerSession.InTuneCents ? "✓" : _tuner.Cents < 0 ? "▲" : "▼";
            else if (Checking && i < _done.Length && _done[i])
            {
                mark = "✓";
                markColor = theme.Good;
            }
            ui.FretboardPeg(neck, i, _stringNames[i], theme.Strings.Color(i, n), i == active, mark, markColor);
        }
        if (!chromatic || !live) return;
        for (var i = 0; i < n; i++)
            if (_tuner.TargetMidi - tuning.Strings[i] is var fret and >= 0) ui.FretboardDot(neck, i, fret, color);
    }

    /// <summary>A button per string, lowest on the left: one locks the tuner to that string.</summary>
    private void DrawStrings(Ui.Ui ui, Tuning tuning)
    {
        var n = tuning.StringCount;
        var locked = _tuner.LockedString;
        Span<float> widths = stackalloc float[n];
        widths.Clear();
        ui.BeginRow(widths);
        for (var i = 0; i < n; i++)
        {
            ui.PushId(i);
            if (ui.Button(_stringNames[i])) _tuner.LockedString = locked == i ? null : i;
            ui.PopId();
        }
        ui.EndRow();
        if (!Checking) ui.Label(T(locked is null ? "tuner.strings.auto" : "tuner.strings.locked"), TextStyle.Small, dim: true);
    }
}

/// <summary>
/// The tuner (docs/flows.md): every seat side by side, each with its gear's tuning, which can be chosen or entered.
/// While it shows, the output is muted if the user wants that and plucks press no buttons.
/// </summary>
internal sealed class TunerScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly ShellContext _shell;
    private readonly TunerPanel[] _panels = new TunerPanel[EngineAbi.MaxInputs];
    private readonly string[] _labels = new string[EngineAbi.MaxInputs], _titles = new string[EngineAbi.MaxInputs];
    private IReadOnlyList<Seat>? _seatsSeen;
    private MachineSettings? _machineSeen;

    public TunerScreen(ShellContext shell)
    {
        _shell = shell;
        for (var k = 0; k < _panels.Length; k++) _panels[k] = new TunerPanel(shell, k);
    }

    private AppHost App => _shell.App;
    private string T(string key) => _shell.T(key);

    public void Leave()
    {
        foreach (var p in _panels) p.Dispose();
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        if (active) _shell.GuitarBusy = true; // strings are being tuned, not pressing buttons
        var settings = App.Settings;
        var seats = settings.Seats;
        var machine = settings.Machine;
        if (!ReferenceEquals(seats, _seatsSeen) || !ReferenceEquals(machine, _machineSeen))
        {
            _seatsSeen = seats;
            _machineSeen = machine;
            foreach (var seat in seats)
            {
                var tuning = machine.TuningOf(seat.Gear);
                _titles[seat.Index] = $"{seat.Gear.Name} · {seat.Profile.Name}";
                _labels[seat.Index] = $"{tuning.Name} ({tuning.Describe(tuning.PrefersFlats, signs: true)})##tuning";
            }
            for (var k = seats.Count; k < _panels.Length; k++) _panels[k].Tuner.Active = false;
        }
        var theme = ui.Theme;
        var content = ui.Content.Inset(24, 20);
        var count = Math.Max(1, seats.Count);
        var column = Math.Min(820, (content.W - 24 * (count - 1)) / count);
        var total = column * count + 24 * (count - 1);
        var left = content.X + (content.W - total) / 2;
        var footer = theme.RowHeight + 3 * theme.Gap;

        ui.BeginPanel(new RectF(left, content.Y, total, theme.TitleSize * 1.5f));
        ui.Label(T("tuner.title"), TextStyle.Title);
        ui.EndPanel();
        var top = content.Y + theme.TitleSize * 1.5f + theme.Gap;
        if (seats.Count == 0)
        {
            ui.BeginPanel(new RectF(left, top, total, content.Bottom - top - footer));
            ui.Label(T(App.Engine.IsRunning ? "seats.none" : "tuner.audio.off"), dim: true);
            ui.Label(T("seats.none.how"), TextStyle.Small, dim: true);
            ui.EndPanel();
        }
        foreach (var seat in seats)
        {
            var k = seat.Index;
            var panel = _panels[k];
            ui.PushId(k);
            ui.BeginPanel(new RectF(left + k * (column + 24), top, column, content.Bottom - top - footer - 2 * theme.Gap));
            ui.Label(_titles[k], TextStyle.Heading);
            ui.BeginScroll("tuner", ui.Remaining);
            panel.Draw(ui);
            ui.Space(8);
            if (k == 0) ui.FocusByDefault();
            if (ui.Button(_labels[k])) OpenTunings(seat, panel);
            var tuning = machine.TuningOf(seat.Gear);
            ui.BeginRow([0, 0, 0]);
            if (ui.Button(T("tuner.custom.new"))) _shell.Screens.Push(new TuningEditScreen(_shell, seat.Gear.Id, tuning, editing: false));
            ui.BeginDisabled(!tuning.IsCustom);
            if (ui.Button(T("tuner.custom.edit"))) _shell.Screens.Push(new TuningEditScreen(_shell, seat.Gear.Id, tuning, editing: true));
            if (ui.Button(T("tuner.custom.delete")))
            {
                settings.Set(machine with { CustomTunings = [.. machine.CustomTunings.Where(c => c.Name != tuning.Name)] });
                panel.Tuner.LockedString = null;
            }
            ui.EndDisabled();
            ui.EndRow();
            var chromatic = panel.Tuner.Chromatic;
            if (ui.Toggle(T("tuner.chromatic"), ref chromatic)) panel.Tuner.Chromatic = chromatic;
            if (ui.Button(T("intonation.open.button"))) _shell.Screens.Push(new IntonationScreen(_shell, k));
            ui.EndScroll();
            ui.EndPanel();
            ui.PopId();
        }

        // For everyone.
        ui.BeginPanel(new RectF(left, content.Bottom - footer + 2 * theme.Gap, total, footer));
        if (seats.Count == 0) ui.FocusByDefault();
        ui.BeginRow([0, 0]);
        var mute = machine.TunerMutesOutput;
        if (ui.Toggle(T("tuner.mute"), ref mute))
        {
            settings.Set(machine with { TunerMutesOutput = mute });
            _panels[0].Tuner.ApplyMute();
        }
        var a4 = machine.ReferenceA;
        if (ui.Slider(T("tuner.a4"), ref a4, 430, 450, 0.1f, "0.0", " Hz")) settings.Set(settings.Machine with { ReferenceA = MathF.Round(a4, 1) });
        ui.EndRow();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void OpenTunings(Seat seat, TunerPanel panel)
    {
        var settings = App.Settings;
        var tunings = settings.Machine.Tunings;
        var current = settings.Machine.TuningOf(seat.Gear);
        PickItem[] items = [.. tunings.Select(t => new PickItem(t.Name, $"{(t.IsCustom ? T("tuner.custom") : t.Instrument.ToString())} · {t.Describe(t.PrefersFlats, signs: true)}"))];
        var selected = Math.Max(0, tunings.ToList().FindIndex(t => t.Id == current.Id));
        var gear = seat.Gear.Id;
        _shell.Screens.Push(new PickerScreen(_shell, T("tuner.tuning"), items, (i, _) =>
        {
            if (i < 0 || settings.Machine.FindGear(gear) is not { } g) return;
            settings.Set(g with { TuningId = tunings[i].Id, Instrument = tunings[i].IsCustom ? g.Instrument : tunings[i].Instrument });
            panel.Tuner.LockedString = null;
        }, selected: selected));
    }
}

/// <summary>What a seat has to tune to before a song: its part's tuning, how far off pitch the recording is, a capo.</summary>
internal sealed record TuneUp(int Seat, string Gear, Instrument Instrument, int[] Strings, double Cents, int Capo)
{
    public string Key => $"{Gear}|{string.Join(',', Strings)}|{Cents:0}";
}

/// <summary>
/// The tuner before a song (docs/flows.md): for every seat whose gear last passed another tuning than its part
/// needs. A seat passes when every string was heard in tune; when all have, the song starts. Skipping stays quiet
/// for that tuning until the app is restarted.
/// </summary>
internal sealed class TuneUpScreen : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Confirm, "tuneup.skip"), new(NavAction.Back, "ui.hint.back")];

    private readonly ShellContext _shell;
    private readonly IReadOnlyList<TuneUp> _needs;
    private readonly Action _then;
    private readonly TunerPanel[] _panels;
    private readonly string[] _titles, _targets;
    private float _passedFor;
    private bool _go;

    /// <summary>The seats that should tune before the open song starts; empty when none or when the user turned this off.</summary>
    public static List<TuneUp> Needed(ShellContext shell)
    {
        var app = shell.App;
        var list = new List<TuneUp>();
        if (!app.Settings.Machine.TunerBeforeSongs || !app.Engine.IsRunning) return list;
        var parts = app.Session.Parts;
        foreach (var seat in app.Settings.Seats)
        {
            if (seat.Index >= parts.Count) break;
            var track = parts[seat.Index].Track;
            if (track.Tuning.Length == 0) continue;
            var need = new TuneUp(seat.Index, seat.Gear.Id, track.Instrument, track.Tuning, track.CentOffset, track.Capo);
            var tuned = seat.Gear.Tuned is { } t && t.AsSpan().SequenceEqual(track.Tuning) && Math.Abs(seat.Gear.TunedCents - track.CentOffset) <= 3;
            if (!tuned && !shell.SkippedTunings.Contains(need.Key)) list.Add(need);
        }
        return list;
    }

    public TuneUpScreen(ShellContext shell, IReadOnlyList<TuneUp> needs, Action then)
    {
        _shell = shell;
        _needs = needs;
        _then = then;
        var settings = shell.App.Settings;
        _panels = [.. needs.Select(n => new TunerPanel(shell, n.Seat) { Checking = true })];
        _titles = new string[needs.Count];
        _targets = new string[needs.Count];
        for (var i = 0; i < needs.Count; i++)
        {
            var n = needs[i];
            var name = SongSources.TuningName(n.Instrument, n.Strings);
            var tuning = new Tuning(name, n.Instrument, n.Strings);
            _panels[i].Tuner.Target = tuning;
            _panels[i].Tuner.CentOffset = n.Cents;
            var seat = settings.Seats[n.Seat];
            _titles[i] = $"{seat.Gear.Name} · {seat.Profile.Name}";
            _targets[i] = $"{name} ({tuning.Describe(tuning.PrefersFlats, signs: true)})"
                + (Math.Abs(n.Cents) >= 1 ? $" · {n.Cents:+0;-0} cents" : "") + (n.Capo > 0 ? $" · {shell.T("tuneup.capo")} {n.Capo}" : "");
        }
    }

    public void Leave()
    {
        foreach (var p in _panels) p.Dispose();
        // Back out of it without playing: the song that was opened for it is closed again.
        if (!_go) _shell.App.Session.Close();
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        if (active) _shell.GuitarBusy = true;
        var theme = ui.Theme;
        var content = ui.Content.Inset(24, 20);
        var count = _needs.Count;
        var column = Math.Min(820, (content.W - 24 * (count - 1)) / count);
        var total = column * count + 24 * (count - 1);
        var left = content.X + (content.W - total) / 2;
        var footer = theme.RowHeight + theme.Gap;
        var head = theme.TitleSize * 1.5f + theme.SmallSize * 1.6f;

        ui.BeginPanel(new RectF(left, content.Y, total, head));
        ui.Label(_shell.T("tuneup.title"), TextStyle.Title);
        ui.Label(_shell.T("tuneup.help"), TextStyle.Small, dim: true);
        ui.EndPanel();
        var all = true;
        for (var i = 0; i < count; i++)
        {
            ui.PushId(i);
            ui.BeginPanel(new RectF(left + i * (column + 24), content.Y + head + theme.Gap, column, content.H - head - theme.Gap - footer));
            ui.Label(_titles[i], TextStyle.Heading);
            ui.TextIn(ui.Reserve(theme.BodySize * 1.5f), _targets[i], _panels[i].Passed ? theme.Good : theme.Text);
            _panels[i].Draw(ui);
            if (_panels[i].Passed) ui.TextIn(ui.Reserve(theme.BodySize * 1.5f), _shell.T("tuneup.passed"), theme.Good);
            ui.EndPanel();
            ui.PopId();
            all &= _panels[i].Passed;
        }
        ui.BeginPanel(new RectF(left, content.Bottom - footer, total, footer));
        ui.BeginRow([0, 240]);
        ui.Reserve();
        ui.FocusByDefault();
        var skip = ui.Button(_shell.T("tuneup.skip"));
        ui.EndRow();
        ui.EndPanel();
        ui.HintBar(Hints);

        // Everyone in tune: a moment to see it, then the song.
        _passedFor = all ? _passedFor + _shell.Dt : 0;
        if (skip || _passedFor > 0.6f)
        {
            var settings = _shell.App.Settings;
            for (var i = 0; i < count; i++)
            {
                var n = _needs[i];
                if (_panels[i].Passed) settings.MarkTuned(n.Gear, n.Instrument, n.Strings, n.Cents, SongSources.TuningName(n.Instrument, n.Strings));
                else _shell.SkippedTunings.Add(n.Key);
            }
            _go = true;
            _shell.Screens.Pop();
            _then();
        }
        else if (active && ui.Back()) _shell.Screens.Pop();
    }
}


/// <summary>A custom tuning being made or changed: its name, the instrument, 4 to 8 strings and the note of each.</summary>
internal sealed class TuningEditScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly int Lowest = Notes.Parse("A0"), Highest = Notes.Parse("E5");
    private static readonly string[] NoteNames = [.. Enumerable.Range(Lowest, Highest - Lowest + 1).Select(m => Notes.Name(m, signs: true))];
    private static readonly string[] Instruments = ["Guitar", "Bass"];

    private readonly ShellContext _shell;
    private readonly string _gear;
    private readonly TextBuffer _name;
    private readonly string? _original;
    private readonly List<int> _strings;
    private readonly string[] _labels;
    private int _instrument;
    private string _nameSeen = "\0";
    private bool _valid, _clash;

    public TuningEditScreen(ShellContext shell, string gear, Tuning start, bool editing)
    {
        _gear = gear;
        _shell = shell;
        _name = new TextBuffer(editing ? start.Name : $"{shell.T("tuner.custom.my")} {start.Name}", 64);
        _original = editing ? start.Name : null;
        _instrument = (int)start.Instrument;
        _strings = [.. start.Strings];
        _labels = [.. Enumerable.Range(1, 8).Select(k => $"{shell.T("tuner.string.label")} {k}")];
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        var machine = _shell.App.Settings.Machine;
        if (!_name.Span.SequenceEqual(_nameSeen))
        {
            _nameSeen = _name.ToString();
            var name = _nameSeen.Trim();
            _clash = name != _original && machine.CustomTunings.Any(c => c.Name == name);
            _valid = name.Length > 0 && !_clash;
        }

        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(_shell.T("tuner.custom.title"), TextStyle.Title);
        ui.BeginScroll("tuning", ui.Remaining);
        ui.FocusByDefault();
        ui.TextField(_shell.T("tuner.custom.name"), _name);
        ui.Choice(_shell.T("tuner.custom.instrument"), ref _instrument, Instruments);
        float count = _strings.Count;
        if (ui.Slider(_shell.T("tuner.custom.strings"), ref count, 4, 8, 1, "0"))
        {
            while (_strings.Count < count) _strings.Insert(0, Math.Max(Lowest, _strings[0] - 5)); // a new low string, a fourth down
            while (_strings.Count > count) _strings.RemoveAt(0);
        }
        ui.Label(_shell.T("tuner.custom.order"), TextStyle.Small, dim: true);
        for (var i = 0; i < _strings.Count; i++)
        {
            ui.PushId(i);
            var note = Math.Clamp(_strings[i], Lowest, Highest) - Lowest;
            if (ui.Choice(_labels[_strings.Count - i - 1], ref note, NoteNames)) _strings[i] = Lowest + note;
            ui.PopId();
        }
        if (_clash) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), _shell.T("tuner.custom.clash"), ui.Theme.Warn);
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(!_valid);
        var save = ui.Button(_shell.T("tuner.custom.save"));
        ui.EndDisabled();
        var cancel = ui.Button(_shell.T("tuner.custom.cancel"));
        ui.EndRow();
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);

        if (save)
        {
            var saved = new CustomTuningData(_nameSeen.Trim(), (Instrument)_instrument, string.Join(' ', _strings.Select(n => Notes.Name(n))));
            var others = machine.CustomTunings.Where(c => c.Name != saved.Name && c.Name != _original);
            // The gear it was made for is in it from now on.
            var next = machine with { CustomTunings = [.. others, saved] };
            if (next.FindGear(_gear) is { } gear) next = next.WithGear(gear with { TuningId = saved.ToTuning()!.Id, Instrument = saved.Instrument });
            _shell.App.Settings.Set(next);
        }
        if (save || cancel || (active && ui.Back())) _shell.Screens.Pop();
    }
}
