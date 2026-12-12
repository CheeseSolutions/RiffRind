using System.Numerics;
using RiffRind.App.Screens;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Ui;

namespace RiffRind.App.Panels.Guitar;

/// <summary>
/// One seat's tuner as it is drawn (M2): the note, a needle and a strobe band, and the strings of the tuning, which
/// can be locked. Drawn into the current panel; the screens around it are <see cref="TunerScreen"/> (all seats side
/// by side) and <see cref="TuneUpScreen"/> (before a song).
/// </summary>
internal sealed class TunerPanel : IDisposable
{
    private static readonly string[] NeedleLabels = ["-50", "-25", "0", "+25", "+50"];
    private const float DiagramHeight = 170, DiagramWidth = 190;

    private readonly ShellContext _shell;
    private readonly TunerSession _tuner;
    private readonly ChordListener _chords;
    private string _chordSeen = "", _chordLine = "";
    private ChordSymbol? _chordShown;
    private Tuning? _chordTuning;
    private IReadOnlyList<ChordFingering> _fingerings = [];
    private double _strobe, _pulse;
    /// <summary>How strongly the other strings show while one is being tuned.</summary>
    private const float OtherStrings = 0.65f;
    private Tuning? _tuningSeen;
    private string[] _stringNames = [];

    public TunerPanel(ShellContext shell, int seat)
    {
        _shell = shell;
        _tuner = new TunerSession(shell.App.Engine, shell.App.Settings, seat);
        _chords = new ChordListener(shell.App.Engine, shell.App.Settings, seat);
    }

    public TunerSession Tuner => _tuner;
    public int Seat => _tuner.Seat;
    /// <summary>Tick the strings off as they are heard in tune (before a song).</summary>
    public bool Checking { get => _tuner.Checking; set => _tuner.Checking = value; }
    /// <summary>Every string was heard in tune.</summary>
    public bool Passed => _tuner.Passed;

    private string T(string key, params (string Name, object Value)[] args) => _shell.T(key, args);

    public void Dispose()
    {
        _tuner.Dispose();
        _chords.Dispose();
    }

    public void Draw(Gui ui)
    {
        _tuner.Active = true;
        _tuner.Update();
        var tuning = _tuner.Tuning;
        if (!ReferenceEquals(tuning, _tuningSeen))
        {
            _tuningSeen = tuning;
            var flats = tuning.PrefersFlats;
            _stringNames = [.. tuning.Strings.Select(n => Notes.Name(n, flats, signs: true))];
            if (_tuner.LockedString >= tuning.StringCount) _tuner.LockedString = null;
        }
        var theme = ui.Theme;
        var cents = _tuner.Cents;
        _tuner.Check(_shell.Dt);
        var color = !_tuner.Live ? theme.TextDim : Math.Abs(cents) <= TunerSession.InTuneCents ? theme.Good : Math.Abs(cents) <= 5 ? theme.Warn : theme.Bad;
        DrawReadout(ui, ui.Reserve(92), tuning, _tuner.Chromatic, color);
        DrawGauge(ui, ui.Reserve(GaugeHeight), _tuner.Live, cents, color);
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
            if (_chordSeen.Length > 0) _chordLine = T("tuner.chord", ("chord", _chordSeen));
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
        var mirrored = _shell.App.Settings.Roster.ProfileOf(Seat).View.Guitar.LeftHanded;
        ui.BeginDisabled(!sounding);
        for (var i = 0; i < _fingerings.Count; i++)
            ui.ChordDiagram(new RectF(row.X + i * width, row.Y, width, row.H).Inset(6, 0), default, _fingerings[i].Frets, _fingerings[i].Fingers, mirrored);
        ui.EndDisabled();
    }

    private void DrawReadout(Gui ui, RectF area, Tuning tuning, bool chromatic, Vector4 color)
    {
        var theme = ui.Theme;
        var reading = _tuner.Reading;
        var flats = !chromatic && tuning.PrefersFlats;
        var r = ui.Px(area);
        var px = MathF.Round(84 * ui.Unit);
        ui.Draw.Text(reading.HasPitch ? Notes.PitchClass(_tuner.TargetMidi, flats, signs: true) : "--", r.X, ui.TextTop(r.CenterY, px, 1), px, color, 1);
        var side = new RectF(area.X + 130, area.Y, area.W - 130, area.H);
        if (!reading.HasPitch)
        {
            ui.TextIn(side with { Y = side.Y + 22, H = 28 }, T("tuner.play"), theme.Text);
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

    /// <summary>
    /// The gauge: a needle over an arc of ±50 cents, as on a meter with its pivot below the glass. Ticks every 5
    /// cents, the in-tune zone in the middle; without a note the needle rests at the flat end.
    /// </summary>
    private void DrawGauge(Gui ui, RectF r, bool live, double cents, Vector4 color)
    {
        var theme = ui.Theme;
        var unit = ui.Unit;
        var box = ui.Px(r);
        ui.Draw.Rect(box, theme.Inset, theme.Radius * unit);
        ui.Draw.Border(box, theme.Hairline, MathF.Max(1, MathF.Round(unit)), theme.Radius * unit);
        // The needle follows the reading like a real one: quickly, without jumping.
        var target = live ? (float)Math.Clamp(cents, -GaugeCents, GaugeCents) : -GaugeCents;
        _needle += (target - _needle) * (1 - MathF.Exp(-_shell.Dt * NeedleSpeed));
        var width = MathF.Min(r.W - 2 * GaugeMargin, GaugeWidth);
        var radius = width / 2 / MathF.Sin(GaugeHalf * MathF.PI / 180);
        float cx = r.CenterX * unit, top = (r.Y + GaugeLabels) * unit, R = radius * unit, cy = top + R;
        static float Angle(float c) => 90 - c * GaugeHalf / GaugeCents; // degrees, counter-clockwise from 3 o'clock: flat is left
        (float X, float Y) At(float c, float distance)
        {
            var a = Angle(c) * MathF.PI / 180;
            return (cx + MathF.Cos(a) * distance, cy - MathF.Sin(a) * distance);
        }
        ui.Draw.PushClip(box);
        var line = MathF.Max(1, MathF.Round(unit));
        ui.Draw.Arc(cx, cy, R - 4 * unit, Angle((float)TunerSession.InTuneCents), Angle(-(float)TunerSession.InTuneCents), theme.Good with { W = 0.55f }, 8 * unit);
        ui.Draw.Arc(cx, cy, R, Angle(GaugeCents), Angle(-GaugeCents), theme.TextDim, 2 * line);
        for (var c = -50; c <= 50; c += 5)
        {
            var length = (c % 25 == 0 ? 18 : c % 10 == 0 ? 12 : 7) * unit;
            var (x0, y0) = At(c, R);
            var (x1, y1) = At(c, R - length);
            ui.Draw.Line(x0, y0, x1, y1, c == 0 ? theme.Text : theme.TextDim, c % 25 == 0 ? 2 * line : line);
            if (c % 25 != 0) continue;
            var (lx, ly) = At(c, R + 13 * unit);
            ui.TextIn(new RectF(lx / unit - 24, ly / unit - 9, 48, 18), NeedleLabels[(c + 50) / 25], theme.TextDim, TextStyle.Small, Align.Center);
        }
        // The needle, from below the glass, with its shadow.
        var (nx, ny) = At(_needle, R - 6 * unit);
        var (bx, by) = At(_needle, R - (r.H - GaugeLabels) * unit - 20 * unit);
        ui.Draw.Line(bx + 2 * unit, by + 3 * unit, nx + 2 * unit, ny + 3 * unit, theme.Shadow, 4 * unit);
        ui.Draw.Line(bx, by, nx, ny, live ? color : theme.TextDisabled, 3 * unit);
        ui.Draw.PopClip();
    }
    private float _needle = -GaugeCents;
    /// <summary>The scale's reach (cents), half its angle (degrees), its widest (units), the room for its labels and its sides, and how fast the needle follows (1/s).</summary>
    private const float GaugeCents = 50, GaugeHalf = 28, GaugeWidth = 560, GaugeLabels = 34, GaugeMargin = 28, NeedleSpeed = 16;
    public const float GaugeHeight = 140;

    /// <summary>
    /// The strobe: stripes drift right when sharp and left when flat, faster the further off, and stand still when
    /// in tune. Stopping the drift tunes to a fraction of a cent.
    /// </summary>
    private void DrawStrobe(Gui ui, RectF r, bool live, double cents)
    {
        const float stripe = 24;
        var theme = ui.Theme;
        if (live) _strobe = (_strobe + Math.Clamp(cents, -50, 50) * 12 * _shell.Dt) % (2 * stripe);
        if (_strobe < 0) _strobe += 2 * stripe;
        ui.Draw.Rect(ui.Px(r), theme.Inset, theme.Radius * ui.Unit);
        var color = !live ? theme.Border : Math.Abs(cents) <= TunerSession.InTuneCents ? theme.Good : theme.Warn;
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
    private void DrawGuitar(Gui ui, Tuning tuning, Vector4 color)
    {
        var theme = ui.Theme;
        var n = tuning.StringCount;
        var view = _shell.App.Settings.Roster.ProfileOf(Seat).View;
        var chromatic = _tuner.Chromatic;
        var live = _tuner.Live;
        var height = Gui.FretboardHeight(n);
        // Before a song there is no scrolling: the neck gives up height so the string buttons still fit.
        if (Checking) height = Math.Clamp(ui.Remaining - theme.RowHeight - theme.BodySize * 1.5f - 3 * theme.Gap, 16 * n, height);
        var area = ui.Reserve(height);
        var neck = ui.Fretboard(area.Inset(4, 6), n, chromatic ? 12 : 5, view.Guitar.LeftHanded, view.Guitar.LowStringOnTop);
        // The string to tune: the locked one, else the one heard, else (before a song) the next still out of tune.
        var active = chromatic ? null : _tuner.LockedString ?? (live ? _tuner.String : null);
        if (active is null && Checking && !chromatic) active = _tuner.NextToPass;
        var ringing = live ? (float)Math.Clamp(_tuner.Reading.Rms / 0.08, 0, 1) : 0;
        var heard = live && _tuner.String == active;
        // Not sounding yet: the string to play breathes, asking to be plucked.
        _pulse = (_pulse + _shell.Dt) % 1.6;
        var waiting = 0.5f + 0.5f * MathF.Sin((float)(_pulse / 1.6 * 2 * Math.PI));
        for (var i = 0; i < n; i++)
        {
            var c = theme.Strings.Color(i, n);
            if (i == active) ui.FretboardString(neck, i, c, 1, heard ? ringing : waiting * 0.6f);
            else ui.FretboardString(neck, i, active is null ? c : c with { W = OtherStrings });
        }
        for (var i = 0; i < n; i++)
        {
            ReadOnlySpan<char> mark = default;
            var markColor = color;
            if (i == active && heard)
            {
                mark = Math.Abs(_tuner.Cents) <= TunerSession.InTuneCents ? "✓" : _tuner.Cents < 0 ? "▲" : "▼";
            }
            else if (Checking && i < _tuner.StringsPassed.Length && _tuner.StringsPassed[i])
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
    private void DrawStrings(Gui ui, Tuning tuning)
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
