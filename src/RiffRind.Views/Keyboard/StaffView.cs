using System.Numerics;
using RiffRind.Charts;
using RiffRind.Charts.Keyboard;
using RiffRind.Music.Notation;
using RiffRind.Play;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Views.Keyboard;

/// <summary>
/// A keyboard chart as sheet music: a grand staff (<see cref="KeyStaves"/>: the right hand on the treble staff, the
/// left on the bass staff) whose notes scroll past a fixed now line from the right, spaced by time like the tab's.
/// Clefs, the key and the time signature stay in the gutter on the left. Noteheads take their hand's colour, or the
/// verdict's. Nothing allocates per frame.
/// </summary>
public sealed class StaffView : IChartView
{
    /// <summary>The colours it draws in: the theme's paper (<see cref="ViewPalette"/>).</summary>
    public ViewPalette Colors { get; set; } = ViewPalette.Stage;

    private Vector4 Ink => Colors.Text;
    private Vector4 Dim => Colors.Dim;
    private Vector4 Mark => Colors.Mark;
    private Vector4 Line => Colors.StaffLine;

    // The grand staff's height in staff spaces: the section and chord lanes, the treble staff, the room between the
    // staves (middle C's ledger line and a little more each side), the bass staff and a margin under it.
    private const float LanesAbove = 4.5f, StaffSpaces = 4, Between = 5.5f, Below = 3f;
    private const float Spaces = LanesAbove + StaffSpaces + Between + StaffSpaces + Below;
    /// <summary>
    /// How far before its downbeat a bar line is drawn, in spaces: notes are spaced by time, so a note on the downbeat
    /// would sit on the line; this keeps it (and most of its accidental) after it.
    /// </summary>
    private const float BarLead = 1.6f;
    /// <summary>A stem's length beyond its last note, in spaces.</summary>
    private const float StemSpaces = 3.5f;

    private readonly ShapeBatch _shapes;
    private readonly TextBatch _text;
    private readonly char[] _buffer = new char[16];
    private Vector4 Paper => new(Colors.Background, 1);
    private readonly (int Place, float X)[] _accidentals = new (int, float)[16];

    // Layout of the current frame (pixels).
    private int _width, _height;
    private float _space, _em, _left, _systemX, _trebleBottom, _bassBottom, _sectionY, _chordY, _headWidth, _stem;
    private ScrollAxis _axis;

    public KeyboardViewOptions Options { get; set; } = new();
    /// <summary>Detection results: hit notes turn green, missed ones red; null shows the chart only.</summary>
    public NoteResults? Results { get; set; }

    public StaffView(Renderer renderer, Font font)
    {
        _shapes = new ShapeBatch(renderer);
        _text = new TextBatch(renderer, font);
    }

    public void Draw(RenderTarget target, int width, int height, Chart chart, double time)
    {
        target.Begin(width, height, Colors.Background);
        var staves = KeyStaves.Of(chart);
        Layout(width, height, staves, chart, time);
        DrawLines();
        DrawBars(chart, staves);
        if (Options.Theory) DrawChordNames(chart, staves);
        DrawSections(chart);
        if (!Options.HideNotes)
        {
            DrawStaff(chart, staves.Treble, _trebleBottom);
            DrawStaff(chart, staves.Bass, _bassBottom);
        }
        DrawGutter(chart, staves);
        _shapes.Line(_axis.NowX, Top(_trebleBottom) - _space * 2, _axis.NowX, _bassBottom + _space * 2, 2, Colors.NowLine);
        _shapes.Flush(width, height);
        _text.Flush(width, height);
        target.End();
    }

    private void Layout(int width, int height, KeyStaves staves, Chart chart, double time)
    {
        _width = width;
        _height = height;
        _space = Math.Clamp(height / Spaces, 4f, 14f);
        _em = _space * 4;
        var top = Math.Max(0, (height - _space * Spaces) / 2);
        _sectionY = top + _space * 0.9f;
        _chordY = top + _space * 2.4f;
        _trebleBottom = top + _space * (LanesAbove + StaffSpaces);
        _bassBottom = _trebleBottom + _space * (Between + StaffSpaces);
        _headWidth = _text.Font.MusicWidth(MusicGlyphs.BlackHead, _em);
        _stem = Math.Max(1.2f, _space * 0.12f);
        // The gutter: the brace, the clefs, the key signature at the now line, the time signature.
        _systemX = _text.Font.MusicWidth(MusicGlyphs.Brace, _bassBottom - Top(_trebleBottom)) + _space * 0.6f;
        _left = GutterWidth(staves.SignatureAt(time), chart, time);
        _axis = new ScrollAxis(time, ScrollAxis.NowLineX(width, _left, _space * 3), Math.Max(40, Options.StaffSpeed) * _space / 10f);
    }

    private float GutterWidth(int signature, Chart chart, double time)
    {
        var x = SignatureX() + Math.Abs(signature) * SignatureStep();
        if (TimeSignatureAt(chart, time) is { } sig) x += _space * 0.6f + TimeSignatureWidth(sig);
        return x + _space * 1.2f;
    }

    private float SignatureX() => _systemX + _space * 3.6f;
    private float SignatureStep() => _space * 1.05f;

    /// <summary>The y of <paramref name="place"/> on the staff whose bottom line is at <paramref name="bottom"/>.</summary>
    private float Y(int place, float bottom) => bottom - place * _space / 2;
    private float Top(float bottom) => Y(Staff.TopLine, bottom);
    private float X(double t) => _axis.X(t);
    private bool Past(double t) => _axis.Past(t);
    private static Vector4 Fade(Vector4 c, bool past) => ScrollAxis.Fade(c, past);

    // ---------------- the staff ----------------

    private void DrawLines()
    {
        var thick = Math.Max(1f, _space * 0.1f);
        foreach (var bottom in (ReadOnlySpan<float>)[_trebleBottom, _bassBottom])
        {
            for (var l = 0; l < 5; l++)
                _shapes.Rect(_systemX, Y(2 * l, bottom) - thick / 2, _width - _systemX, thick, Line);
        }
    }

    private void DrawBars(Chart chart, KeyStaves staves)
    {
        var bars = staves.Bars;
        var from = _axis.TimeAt(_left);
        var to = _axis.TimeAt(_width);
        var thick = Math.Max(1.2f, _space * 0.14f);
        for (var b = Math.Max(0, staves.BarAt(from)); b < bars.Length; b++)
        {
            var bar = bars[b];
            if (bar.Time > to) break;
            var x = X(bar.Time) - _space * BarLead;
            if (x < _left) continue;
            _shapes.Rect(x - thick / 2, Top(_trebleBottom), thick, _bassBottom - Top(_trebleBottom), Line);
            bar.Measure.TryFormat(_buffer, out var n);
            _text.Add(_buffer.AsSpan(0, n), x + 3, Top(_trebleBottom) - _space * 1.6f, _space * 1.1f, Dim);
            // A new key: its signature just before the bar line that starts it.
            if (bar.NewKey && b > 0)
            {
                var w = Math.Abs(bar.Signature) * SignatureStep();
                DrawSignature(bar.Signature, x - w - _space * 0.4f, Dim);
            }
        }
        // A new time signature: before the bar line where it starts (the gutter shows the one at the now line).
        foreach (var sig in chart.TimeSignatures)
        {
            if (sig.Time < from || sig.Time > to || sig.Time <= chart.TimeSignatures[0].Time) continue;
            var w = TimeSignatureWidth(sig);
            DrawTimeSignature(sig, X(sig.Time) - _space * BarLead - w - _space * 0.4f, Dim);
        }
    }

    private void DrawGutter(Chart chart, KeyStaves staves)
    {
        _shapes.Rect(0, 0, _left, _height, Paper);
        var top = Top(_trebleBottom);
        // The brace, from the treble staff's top line to the bass staff's bottom line (a brace is an em high).
        var span = _bassBottom - top;
        _text.Music(MusicGlyphs.Brace, _systemX - _text.Font.MusicWidth(MusicGlyphs.Brace, span) - _space * 0.3f, _bassBottom, span, Dim);
        _shapes.Rect(_systemX - 1, top, Math.Max(1.5f, _space * 0.14f), _bassBottom - top, Line);
        var clefX = _systemX + _space * 0.5f;
        _text.Music(MusicGlyphs.GClef, clefX, Y(Staff.ClefLine(Clef.Treble), _trebleBottom), _em, Ink);
        _text.Music(MusicGlyphs.FClef, clefX, Y(Staff.ClefLine(Clef.Bass), _bassBottom), _em, Ink);
        var signature = staves.SignatureAt(_axis.Now);
        DrawSignature(signature, SignatureX(), Ink);
        if (TimeSignatureAt(chart, _axis.Now) is { } sig)
            DrawTimeSignature(sig, SignatureX() + Math.Abs(signature) * SignatureStep() + _space * 0.6f, Ink);
    }

    /// <summary>A key signature from <paramref name="x"/> on both staves.</summary>
    private void DrawSignature(int signature, float x, Vector4 color)
    {
        var glyph = signature > 0 ? MusicGlyphs.Sharp : MusicGlyphs.Flat;
        for (var i = 0; i < Math.Min(7, Math.Abs(signature)); i++)
        {
            var ax = x + i * SignatureStep();
            _text.Music(glyph, ax, Y(Staff.SignaturePlace(signature, i, Clef.Treble), _trebleBottom), _em, color);
            _text.Music(glyph, ax, Y(Staff.SignaturePlace(signature, i, Clef.Bass), _bassBottom), _em, color);
        }
    }

    private static TimeSignature? TimeSignatureAt(Chart chart, double time)
    {
        TimeSignature? at = null;
        foreach (var sig in chart.TimeSignatures)
        {
            if (sig.Time > time + 1e-6 && at is not null) break;
            at = sig;
        }
        return at;
    }

    private float TimeSignatureWidth(TimeSignature sig) => Math.Max(DigitsWidth(sig.Numerator), DigitsWidth(sig.Denominator));

    private float DigitsWidth(int number)
    {
        number.TryFormat(_buffer, out var n);
        var w = 0f;
        for (var i = 0; i < n; i++) w += _text.Font.MusicWidth(MusicGlyphs.TimeDigit0 + _buffer[i] - '0', _em);
        return w;
    }

    /// <summary>A time signature from <paramref name="x"/> on both staves: the upper number over the middle line, the lower under it.</summary>
    private void DrawTimeSignature(TimeSignature sig, float x, Vector4 color)
    {
        var w = TimeSignatureWidth(sig);
        foreach (var bottom in (ReadOnlySpan<float>)[_trebleBottom, _bassBottom])
        {
            Digits(sig.Numerator, x + (w - DigitsWidth(sig.Numerator)) / 2, Y(6, bottom), color);
            Digits(sig.Denominator, x + (w - DigitsWidth(sig.Denominator)) / 2, Y(2, bottom), color);
        }
    }

    private void Digits(int number, float x, float baseline, Vector4 color)
    {
        number.TryFormat(_buffer, out var n);
        for (var i = 0; i < n; i++) x += _text.Music(MusicGlyphs.TimeDigit0 + _buffer[i] - '0', x, baseline, _em, color);
    }

    // ---------------- words over the staff ----------------

    private void DrawSections(Chart chart)
    {
        var to = _axis.TimeAt(_width);
        var size = _space * 1.3f;
        var current = chart.SectionAt(_axis.Now);
        for (var i = Math.Max(0, current); i < chart.Sections.Length; i++)
        {
            var section = chart.Sections[i];
            if (section.Start > to) break;
            var title = Options.Theory && chart.Theory.KeyChanges[i] ? chart.Theory.SectionTitles[i] : section.Name;
            var x = Math.Max(X(section.Start), _left + 4);
            // The current section sticks to the left until the next one pushes it out.
            if (i + 1 < chart.Sections.Length)
                x = Math.Min(x, X(chart.Sections[i + 1].Start) - _text.Font.Width(title, size, 1) - _space * 2);
            _text.Add(title, x + 4, _sectionY - size * 0.6f, size, Mark, face: 1);
        }
    }

    private void DrawChordNames(Chart chart, KeyStaves staves)
    {
        var times = staves.ChordTimes;
        var names = chart.Theory.ChordNames;
        var from = _axis.TimeAt(_left);
        var to = _axis.TimeAt(_width + 100);
        var size = _space * 1.4f;
        for (var c = Chart.LowerBound(times, from, static t => t); c < times.Length && c < names.Length; c++)
        {
            if (times[c] > to) break;
            if (names[c] is not { Length: > 0 } name) continue;
            _text.AddCentered(name, X(times[c]), _chordY, size, Fade(Ink, Past(times[c])), face: 1);
        }
    }

    // ---------------- notes ----------------

    private void DrawStaff(Chart chart, KeyStaff staff, float bottom)
    {
        var onsets = staff.Onsets;
        var to = _axis.TimeAt(_width + _space * 4);
        var k = Math.Max(0, staff.FirstOnset(_axis.TimeAt(_left - _space * 4)) - 1);
        // Back to the start of the beamed group the first onset is in: a beam's slant and stems are the group's.
        while (k > 0 && onsets[k - 1].BeamsWith(onsets[k])) k--;
        while (k < onsets.Length && onsets[k].Time <= to)
        {
            var end = k;
            while (end + 1 < onsets.Length && onsets[end].BeamsWith(onsets[end + 1])) end++;
            if (onsets[k].IsRest) DrawRest(onsets[k], bottom);
            else DrawGroup(chart, staff, k, end, bottom);
            k = end + 1;
        }
    }

    /// <summary>The onsets <paramref name="first"/> … <paramref name="last"/>: one note or chord, or a beamed group.</summary>
    private void DrawGroup(Chart chart, KeyStaff staff, int first, int last, float bottom)
    {
        var onsets = staff.Onsets;
        // The stems go the way that keeps the notes farthest from the middle line inside the staff's reach.
        int low = int.MaxValue, high = int.MinValue;
        for (var k = first; k <= last; k++)
        {
            low = Math.Min(low, staff.Notes[onsets[k].FirstNote].Place);
            high = Math.Max(high, staff.Notes[onsets[k].FirstNote + onsets[k].Count - 1].Place);
        }
        var up = Staff.MiddleLine - low >= high - Staff.MiddleLine;
        var middle = Y(Staff.MiddleLine, bottom);
        // A beam is level, past the stem end of the group's note nearest it.
        var beamY = up ? float.MaxValue : float.MinValue;
        for (var k = first; k <= last; k++)
        {
            var end = StemEnd(staff, onsets[k], up, bottom, middle);
            beamY = up ? Math.Min(beamY, end) : Math.Max(beamY, end);
        }
        for (var k = first; k <= last; k++)
        {
            var o = onsets[k];
            var x = X(o.Time);
            if (x < _left - _space * 2) continue;
            var past = Past(o.Time);
            var ink = Fade(Ink, past);
            DrawChord(chart, staff, o, x, up, bottom);
            if (o.Value >= 1) continue;   // a whole note has no stem
            var stemX = up ? x + _headWidth / 2 - _stem : x - _headWidth / 2;
            var near = Y(staff.Notes[up ? o.FirstNote : o.FirstNote + o.Count - 1].Place, bottom);
            var end = first == last ? StemEnd(staff, o, up, bottom, middle) : beamY;
            if (stemX >= _left) _shapes.Rect(stemX, Math.Min(near, end), _stem, Math.Abs(end - near), ink);
            if (o.Beams == 0) continue;
            if (first == last)
            {
                if (stemX >= _left) _text.Music(MusicGlyphs.Flag(o.Beams, up), stemX, end, _em, ink);
                continue;
            }
            DrawBeams(onsets, k, first, last, stemX, beamY, up, ink);
        }
    }

    /// <summary>Where a lone onset's stem ends: a stem's length past its far note, reaching the middle line at least.</summary>
    private float StemEnd(KeyStaff staff, in Onset o, bool up, float bottom, float middle)
    {
        var far = Y(staff.Notes[up ? o.FirstNote + o.Count - 1 : o.FirstNote].Place, bottom);
        return up ? Math.Min(far - _space * StemSpaces, middle) : Math.Max(far + _space * StemSpaces, middle);
    }

    /// <summary>The beams from onset <paramref name="k"/> toward the next in its group: full ones as many as both have, a stub for what only one has.</summary>
    private void DrawBeams(Onset[] onsets, int k, int first, int last, float stemX, float beamY, bool up, Vector4 ink)
    {
        var o = onsets[k];
        var thick = _space * 0.5f;
        var step = _space * 0.75f * (up ? 1 : -1);
        float Level(int b) => up ? beamY + b * step : beamY + b * step - thick;
        var stemOf = up ? _headWidth / 2 - _stem : -_headWidth / 2;
        if (k < last)
        {
            var next = onsets[k + 1];
            var x1 = X(next.Time) + stemOf;
            for (var b = 0; b < Math.Min(o.Beams, next.Beams); b++) Beam(stemX, x1 + _stem, Level(b));
            for (var b = next.Beams; b < o.Beams; b++)
                if (k == first || onsets[k - 1].Beams <= b) Beam(stemX, stemX + Math.Min(_space * 1.2f, (x1 - stemX) / 2), Level(b));
        }
        else
        {
            var x0 = X(onsets[k - 1].Time) + stemOf;
            for (var b = onsets[k - 1].Beams; b < o.Beams; b++) Beam(stemX + _stem - Math.Min(_space * 1.2f, (stemX - x0) / 2), stemX + _stem, Level(b));
        }

        void Beam(float a, float b, float y)
        {
            // (A beam into the gutter is cut at its edge; a stub of a note already under it is not drawn.)
            if (stemX < _left && b - a < _space * 1.5f) return;
            a = Math.Max(a, _left);
            if (b > a) _shapes.Rect(a, y, b - a, thick, ink);
        }
    }

    /// <summary>The most notes of a chord whose seconds are set beside each other (more are drawn as they come).</summary>
    private const int MostInChord = 16;

    /// <summary>An onset's noteheads, with their ledger lines, accidentals and dots; a second's two notes side by side.</summary>
    private void DrawChord(Chart chart, KeyStaff staff, in Onset o, float x, bool up, float bottom)
    {
        var head = MusicGlyphs.Head(o.Value);
        var headWidth = _text.Font.MusicWidth(head, _em);
        var ledger = Math.Max(1f, _space * 0.12f);
        var past = Past(o.Time);
        var hands = KeyHands.Of(chart).Fingering.Hands;
        // Two notes a step apart can't both sit on the stem's side: with a stem up the upper one goes right of it,
        // with a stem down the lower one goes left (worked from the stem's end, so a cluster alternates).
        var count = Math.Min(o.Count, MostInChord);
        var notes = staff.Notes.AsSpan(o.FirstNote, o.Count);
        Span<bool> moved = stackalloc bool[MostInChord];
        if (up)
            for (var i = 1; i < count; i++) moved[i] = notes[i].Place - notes[i - 1].Place == 1 && !moved[i - 1];
        else
            for (var i = count - 2; i >= 0; i--) moved[i] = notes[i + 1].Place - notes[i].Place == 1 && !moved[i + 1];
        var aside = headWidth - _stem;
        var leftmost = x - headWidth / 2 - (!up && moved[..count].Contains(true) ? aside : 0);
        var accidentals = 0;
        for (var i = 0; i < o.Count; i++)
        {
            var note = notes[i];
            var y = Y(note.Place, bottom);
            var hx = x - headWidth / 2 + (i < count && moved[i] ? up ? aside : -aside : 0);
            if (hx + headWidth < _left) continue;
            // Ledger lines out to the note.
            for (var p = Staff.BottomLine - 2; p >= note.Place; p -= 2) _shapes.Rect(hx - _space * 0.4f, Y(p, bottom) - ledger / 2, headWidth + _space * 0.8f, ledger, Fade(Line, past));
            for (var p = Staff.TopLine + 2; p <= note.Place; p += 2) _shapes.Rect(hx - _space * 0.4f, Y(p, bottom) - ledger / 2, headWidth + _space * 0.8f, ledger, Fade(Line, past));
            var color = Fade(Colors.Ink(Options.NoteColor(HandIndex(hands[note.Sound]))), past);
            var look = NoteLook.Of(Results, chart, note.Sound, _axis.Now);
            if (look.Judged)
            {
                color = look.State == NoteState.Hit ? Colors.Hit : Colors.Miss;
            }
            else if (look.Expected)
            {
                // The note to play while the song waits for it: a bright box around it (a wrong attack makes it flare).
                var frame = Vector4.Lerp(Colors.Strong with { W = 0.9f }, Colors.Wrong, look.Wrong);
                var pad = _space * (0.25f + 0.2f * look.Wrong);
                _shapes.Rect(hx - pad, y - _space / 2 - pad, headWidth + 2 * pad, _space + 2 * pad, frame);
                _shapes.Rect(hx - pad * 0.4f, y - _space / 2 - pad * 0.4f, headWidth + pad * 0.8f, _space + pad * 0.8f, Paper);
            }
            _text.Music(head, hx, y, _em, color);
            // A dot in the space (a note on a line has it in the space above), right of every head.
            if (o.Dotted) _text.Music(MusicGlyphs.Dot, x + headWidth / 2 + (up && moved[..count].Contains(true) ? aside : 0) + _space * 0.4f, Y(note.Place | 1, bottom), _em, color);
            if (note.Accidental is { } alter)
            {
                var glyph = MusicGlyphs.Accidental(alter);
                var ax = AccidentalX(note.Place, glyph, leftmost, accidentals);
                if (accidentals < _accidentals.Length) _accidentals[accidentals++] = (note.Place, ax);
                _text.Music(glyph, ax, y, _em, Fade(Ink, past));
            }
        }

    }

    /// <summary>
    /// Where an accidental goes left of the heads starting at <paramref name="headX"/>: the first column that none of
    /// the chord's accidentals already placed (<paramref name="placed"/> of them) would touch.
    /// </summary>
    private float AccidentalX(int place, int glyph, float headX, int placed)
    {
        var width = _text.Font.MusicWidth(glyph, _em);
        var x = headX - width - _space * 0.25f;
        for (var moved = true; moved;)
        {
            moved = false;
            for (var i = 0; i < placed; i++)
            {
                if (Math.Abs(_accidentals[i].Place - place) < 6 && Math.Abs(_accidentals[i].X - x) < width)
                {
                    x = _accidentals[i].X - width - _space * 0.15f;
                    moved = true;
                }
            }
        }
        return x;
    }

    private static int HandIndex(KeyHand hand) => hand switch { KeyHand.Left => 1, KeyHand.Right => 2, _ => 0 };

    private void DrawRest(in Onset o, float bottom)
    {
        var x = X(o.Time) + _space * 0.6f;
        if (x < _left) return;
        var glyph = MusicGlyphs.Rest(o.Value);
        // A whole rest hangs from the fourth line; the others stand on or around the middle line.
        var place = glyph == MusicGlyphs.WholeRest ? 6 : Staff.MiddleLine;
        var color = Fade(Dim, Past(o.Time));
        _text.Music(glyph, x, Y(place, bottom), _em, color);
        if (o.Dotted) _text.Music(MusicGlyphs.Dot, x + _text.Font.MusicWidth(glyph, _em) + _space * 0.3f, Y(5, bottom), _em, color);
    }

    public void Dispose()
    {
        _shapes.Dispose();
        _text.Dispose();
    }
}
