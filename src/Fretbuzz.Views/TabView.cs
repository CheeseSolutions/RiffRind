using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// Scrolling tablature (M8). Notes pass a fixed playhead from the right, spaced by time (no staff notation).
/// The plain tab shows fret numbers, sustains, chord names and short technique marks in string colors; the
/// technical tab adds rhythm (stems, beams, flags, dots, rests), fingerings and full technique notation (P.M.
/// and let-ring spans, bend arrows, slides, hammer-on/pull-off arcs, vibrato). Nothing allocates per frame.
/// </summary>
public sealed class TabView : IDisposable
{
    private static readonly string[] NoteNames = ["C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];
    private static readonly Vector4 White = new(0.95f, 0.95f, 0.97f, 1), Dim = new(0.6f, 0.6f, 0.68f, 1),
        Line = new(0.42f, 0.42f, 0.5f, 1), Mark = new(1f, 0.85f, 0.4f, 1), BendColor = new(0.6f, 0.88f, 1f, 1),
        Playhead = new(1f, 1f, 1f, 0.8f);

    private readonly ShapeBatch _shapes;
    private readonly TextBatch _text;
    private readonly char[] _buffer = new char[64];
    private readonly Vector4 _bg = new(ViewColors.Background, 1);

    // Layout of the current frame (pixels).
    private int _width, _height, _strings;
    private float _gap, _pps, _playX, _left, _sectionY, _chordY, _markY, _staffTop, _staffBottom, _stemTop, _fretPx;
    private double _now;
    private bool _technical;

    public ViewSettings Settings { get; set; } = new();
    /// <summary>The strings' colours (the theme's).</summary>
    public Fretbuzz.Ui.StringPalette Palette { get; set; } = Fretbuzz.Ui.StringPalette.Standard;
    /// <summary>Detection results: hit numbers turn green, missed ones red; null shows the chart only.</summary>
    public NoteResults? Results { get; set; }
    private static readonly Vector4 HitText = new(0.5f, 1f, 0.55f, 1), MissText = new(1f, 0.35f, 0.3f, 1);

    public TabView(Renderer renderer, Font font)
    {
        _shapes = new ShapeBatch(renderer);
        _text = new TextBatch(renderer, font);
    }

    /// <summary>Draws <paramref name="chart"/> at chart time <paramref name="time"/> into <paramref name="target"/>.</summary>
    public void Draw(RenderTarget target, int width, int height, ChartData chart, double time, bool technical)
    {
        target.Begin(width, height, ViewColors.Background);
        Layout(width, height, chart, time, technical);

        DrawGrid(chart);
        if (_technical) DrawRhythm(chart);
        DrawChordNames(chart);
        DrawScales(chart);
        DrawNotes(chart);
        DrawSections(chart);
        DrawGutter(chart);
        _shapes.Line(_playX, _chordY - _gap * 0.3f, _playX, _technical ? _stemTop + _gap * 2.3f : _staffBottom + _gap * 0.6f, 2, Playhead);

        _shapes.Flush(width, height);
        _text.Flush(width, height);
        target.End();
    }

    private void Layout(int width, int height, ChartData chart, double time, bool technical)
    {
        _width = width;
        _height = height;
        _now = time;
        _technical = technical;
        _strings = chart.Strings;
        // Lanes in string gaps: section, chord names, marks (3.6) + staff + rhythm (3.2) or a margin (1).
        var lanes = 3.6f + (_technical ? 3.4f : 1f);
        _gap = Math.Clamp(height / (Math.Max(1, _strings - 1) + lanes), 10f, 42f);
        var block = _gap * (Math.Max(1, _strings - 1) + lanes);
        var top = Math.Max(0, (height - block) / 2);
        _sectionY = top + _gap * 0.55f;
        _chordY = top + _gap * 1.55f;
        _markY = top + _gap * 2.6f;
        _staffTop = top + _gap * 3.6f;
        _staffBottom = _staffTop + (_strings - 1) * _gap;
        _stemTop = _staffBottom + _gap * 0.75f;
        _fretPx = _gap * 0.82f;
        _pps = Math.Max(40, Settings.TabSpeed) * _gap / 24f;
        _left = _gap * 1.6f;
        _playX = Math.Max(_left + _gap * 2, width * 0.2f);
    }

    private float X(double t) => _playX + (float)(t - _now) * _pps;
    private double TimeAt(float x) => _now + (x - _playX) / _pps;
    private float StringY(int s) => _staffTop + (Settings.LowStringOnTop ? s : _strings - 1 - s) * _gap;
    private bool Past(double t) => t < _now - 0.03;
    private static Vector4 Fade(Vector4 c, bool past) => past ? c with { W = c.W * 0.4f } : c;

    // ---------------- grid ----------------

    private void DrawGrid(ChartData chart)
    {
        for (var s = 0; s < _strings; s++)
        {
            var c = _technical ? Line : Vector4.Lerp(Line, Palette.Color(s, _strings), 0.45f);
            _shapes.Rect(_left, StringY(s) - 0.75f, _width - _left, 1.5f, c);
        }
        var from = TimeAt(_left);
        var to = TimeAt(_width);
        for (var i = chart.FirstBeat(from); i < chart.Beats.Length; i++)
        {
            var b = chart.Beats[i];
            if (b.Time > to) break;
            var x = X(b.Time);
            if (x < _left) continue;
            if (b.IsDownbeat)
            {
                _shapes.Rect(x - 1, _staffTop, 2, _staffBottom - _staffTop, Dim);
                b.Measure.TryFormat(_buffer, out var n);
                _text.Add(_buffer.AsSpan(0, n), x + 3, _staffTop - _gap * 0.62f, _gap * 0.45f, Dim);
            }
            else if (!_technical)
                _shapes.Rect(x - 0.5f, _staffTop, 1, _staffBottom - _staffTop, Line with { W = 0.35f });
        }
        // Time signature changes.
        foreach (var sig in chart.Song.TimeSignatures)
        {
            if (sig.Time < from || sig.Time > to) continue;
            var x = X(sig.Time) + _gap * 0.55f;
            var mid = (_staffTop + _staffBottom) / 2;
            sig.Numerator.TryFormat(_buffer, out var n);
            _text.AddCentered(_buffer.AsSpan(0, n), x, mid - _gap * 0.6f, _gap * 1.05f, Dim, face: 1);
            sig.Denominator.TryFormat(_buffer, out n);
            _text.AddCentered(_buffer.AsSpan(0, n), x, mid + _gap * 0.6f, _gap * 1.05f, Dim, face: 1);
        }
    }

    /// <summary>The string names on the left, over anything that scrolled past.</summary>
    private void DrawGutter(ChartData chart)
    {
        _shapes.Rect(0, 0, _left, _height, _bg);
        _shapes.Rect(_left - 2, _staffTop - _gap * 0.3f, 2, _staffBottom - _staffTop + _gap * 0.6f, Dim);
        var tuning = chart.Track.Tuning;
        for (var s = 0; s < _strings && s < tuning.Length; s++)
        {
            var name = NoteNames[((tuning[s] % 12) + 12) % 12];
            _text.AddCentered(name, _left * 0.5f, StringY(s), _gap * 0.6f, _technical ? Dim : Palette.Color(s, _strings), face: 1);
        }
    }

    private void DrawSections(ChartData chart)
    {
        var from = TimeAt(_left);
        var to = TimeAt(_width);
        var current = chart.SectionAt(_now);
        for (var i = Math.Max(0, current); i < chart.Sections.Length; i++)
        {
            var section = chart.Sections[i];
            if (section.Start > to) break;
            // The key where it is set or changes ("Verse · G major").
            var title = Settings.Theory != TheoryLabels.Off && chart.Theory.KeyChanges[i] ? chart.Theory.SectionTitles[i] : section.Name;
            var x = Math.Max(X(section.Start), _left + 4);
            // The current section sticks to the left until the next one pushes it out.
            if (i + 1 < chart.Sections.Length)
                x = Math.Min(x, X(chart.Sections[i + 1].Start) - _text.Font.Width(title, _gap * 0.6f, 1) - _gap);
            if (section.Start >= from) _shapes.Rect(X(section.Start) - 1, _sectionY - _gap * 0.4f, 2, _staffTop - _sectionY, Mark with { W = 0.5f });
            _text.Add(title, x + 4, _sectionY - _gap * 0.38f, _gap * 0.6f, Mark, face: 1);
        }
    }

    private void DrawChordNames(ChartData chart)
    {
        if (Settings.Theory == TheoryLabels.Off) return;
        var numerals = Settings.Theory == TheoryLabels.NamesAndNumerals;
        var size = _gap * 0.68f;
        var from = TimeAt(_left);
        var to = TimeAt(_width + 100);
        for (var c = ChartData.LowerBound(chart.Chords, from, static ch => ch.Time); c < chart.Chords.Length; c++)
        {
            var chord = chart.Chords[c];
            if (chord.Time > to) break;
            if (chart.ChordRepeats[c] || chart.Theory.ChordNames[c] is not { Length: > 0 } name) continue;
            var past = Past(chord.Time);
            var x = X(chord.Time);
            _text.AddCentered(name, x, _chordY, size, Fade(White, past), face: 1);
            // The degree after the name, smaller and in the section colour: "Em vi".
            if (numerals && chart.Theory.ChordNumerals[c] is { Length: > 0 } numeral)
                _text.Add(numeral, x + _text.Font.Width(name, size, 1) / 2 + _gap * 0.2f, _chordY - _gap * 0.3f, _gap * 0.5f, Fade(Mark, past), face: 1);
        }
    }

    /// <summary>
    /// Each single-note passage's scale over it, in the chord name lane, with a thin line along the passage; a passage
    /// in the same scale as the one just before gets the line only.
    /// </summary>
    private void DrawScales(ChartData chart)
    {
        if (Settings.Theory == TheoryLabels.Off) return;
        var from = TimeAt(_left);
        var to = TimeAt(_width + 100);
        var phrases = chart.Theory.Phrases;
        var y = _chordY + _gap * 0.42f;
        foreach (var phrase in phrases)
        {
            if (phrase.End < from) continue;
            if (phrase.Start > to) break;
            var past = Past(phrase.End);
            float x0 = Math.Max(_left, X(phrase.Start)), x1 = Math.Min(_width, X(phrase.End));
            if (x1 > x0) _shapes.Rect(x0, y, x1 - x0, 1.5f, Fade(BendColor with { W = 0.6f }, past));
            if (!phrase.Repeats)
                _text.Add(phrase.Name, X(phrase.Start), _chordY - _gap * 0.3f, _gap * 0.55f, Fade(BendColor, past), face: 1);
        }
    }

    // ---------------- notes ----------------

    private void DrawNotes(ChartData chart)
    {
        var to = TimeAt(_width + 50);
        var notes = chart.Notes;
        // Marks are per onset (a chord gets one "P.M."), so collect them across the notes struck together.
        var groupTime = double.NaN;
        var groupMarks = Technique.None;
        var groupBend = 0.0;
        var pmOpen = false;
        var ringOpen = false;
        for (var i = chart.FirstNote(TimeAt(_left)); i < notes.Length; i++)
        {
            ref readonly var note = ref notes[i];
            if (note.Time > to) break;
            if (note.Time != groupTime)
            {
                if (!double.IsNaN(groupTime)) GroupMarks(chart, groupTime, groupMarks, groupBend, i, ref pmOpen, ref ringOpen);
                groupTime = note.Time;
                groupMarks = Technique.None;
                groupBend = 0;
            }
            groupMarks |= note.Techniques;
            groupBend = Math.Max(groupBend, note.MaxBend);
            DrawNote(chart, i);
        }
        if (!double.IsNaN(groupTime)) GroupMarks(chart, groupTime, groupMarks, groupBend, notes.Length, ref pmOpen, ref ringOpen);
    }

    private void DrawNote(ChartData chart, int i)
    {
        ref readonly var note = ref chart.Notes[i];
        var x = X(note.Time);
        var y = StringY(note.String);
        var past = Past(note.Time);
        var color = _technical ? White : Palette.Color(note.String, _strings);
        var end = note.Time + note.Sustain;
        var next = chart.NextOnString[i];
        ref readonly var after = ref next >= 0 ? ref chart.Notes[next] : ref note;

        // Label text.
        var label = _buffer.AsSpan();
        int n;
        if (note.Has(Technique.Mute)) { label[0] = 'X'; n = 1; }
        else
        {
            note.Fret.TryFormat(label[1..], out n);
            if (note.Has(Technique.Harmonic)) { label[0] = '<'; label[n + 1] = '>'; n += 2; }
            else if (note.Has(Technique.Ghost)) { label[0] = '('; label[n + 1] = ')'; n += 2; }
            else label = label[1..];
        }
        label = label[..n];
        var w = _text.Font.Width(label, _fretPx, 1);
        var half = w / 2 + _gap * 0.12f;

        // Sustain, slide.
        var slideTo = note.SlideTo >= 0 ? note.SlideTo : note.UnpitchedSlideTo;
        var linkedSlide = slideTo >= 0 && next >= 0 && after.Time - end < 0.08 && after.Fret == slideTo;
        if (slideTo >= 0)
        {
            var x1 = linkedSlide ? X(after.Time) - _text.Font.Width("00", _fretPx, 1) / 2 - 2 : Math.Max(X(end), x + _gap * 1.4f);
            var dy = (slideTo > note.Fret ? -1 : 1) * _gap * 0.3f;
            _shapes.Line(x + half, y - dy * 0.5f, x1, y + dy * 0.5f, Math.Max(1.5f, _gap * 0.08f), Fade(color, past));
        }
        else if (note.Sustain >= 0.05 && X(end) > x + half)
        {
            var thick = _technical ? Math.Max(1.5f, _gap * 0.08f) : _gap * 0.26f;
            _shapes.Rect(x + half, y - thick / 2, X(end) - x - half, thick, Fade(color with { W = _technical ? 0.55f : 0.45f }, past));
        }

        // Hammer-on / pull-off / tap arc to the next note on the string.
        if (next >= 0 && (after.Has(Technique.HammerOn) || after.Has(Technique.PullOff)) && after.Time - note.Time < 2)
        {
            var x1 = X(after.Time);
            var top = y - _gap * 0.42f;
            _shapes.Arc(x, top, x1, top, -_gap * 0.22f, Math.Max(1.2f, _gap * 0.06f), Fade(Dim, past));
            if (_technical)
                _text.AddCentered(after.Has(Technique.HammerOn) ? "h" : "p", (x + x1) / 2, top - _gap * 0.45f, _gap * 0.5f, Fade(Dim, past));
        }

        // Bend arrow up from the number toward the mark lane.
        if (note.MaxBend > 0)
        {
            var bx = x + half;
            var bx1 = Math.Max(bx + _gap * 0.6f, Math.Min(X(end), bx + _gap * 1.2f));
            var tip = _markY + _gap * 0.35f;
            _shapes.Arc(bx, y, bx1, tip, _gap * 0.15f, Math.Max(1.5f, _gap * 0.07f), Fade(BendColor, past));
            _shapes.Line(bx1, tip, bx1 - _gap * 0.15f, tip + _gap * 0.25f, Math.Max(1.5f, _gap * 0.07f), Fade(BendColor, past));
            _shapes.Line(bx1, tip, bx1 + _gap * 0.15f, tip + _gap * 0.25f, Math.Max(1.5f, _gap * 0.07f), Fade(BendColor, past));
            if (Released(note) && note.Sustain > 0.1)
            {
                var rx = Math.Max(bx1 + _gap * 0.5f, X(end));
                _shapes.Arc(bx1, tip, rx, y - _gap * 0.3f, -_gap * 0.1f, Math.Max(1.5f, _gap * 0.07f), Fade(BendColor, past));
            }
        }

        // The number, on a patch of background that cuts the string line.
        if (x + half < _left) return;
        var patch = _bg;
        var labelColor = Fade(note.Has(Technique.Ghost) ? color with { W = 0.75f } : color, past);
        if (Results is { } r && ReferenceEquals(r.Chart, chart) && r.State[i] is NoteState.Hit or NoteState.Miss)
        {
            var hit = r.State[i] == NoteState.Hit;
            labelColor = hit ? HitText : MissText;
            // A highlight behind the number as the verdict arrives.
            var ago = (float)(_now - r.JudgedAt[i]);
            if (ago is >= 0 and < 0.4f) patch = Vector4.Lerp((labelColor * 0.45f) with { W = 1 }, _bg, ago / 0.4f);
        }
        else if (Results is { Next: >= 0 } waiting && ReferenceEquals(waiting.Chart, chart) && chart.GroupOfNote[i] == waiting.Next)
        {
            // The note to play while the song waits for it: a bright box around it (a wrong attack makes it flare).
            var wrong = NoteResults.WallNow - waiting.WrongAt is var ago and >= 0 and < 0.5 ? (float)(1 - ago / 0.5) : 0;
            var frame = Vector4.Lerp(new Vector4(1, 1, 1, 0.9f), new Vector4(1f, 0.8f, 0.3f, 1), wrong);
            var pad = _gap * (0.12f + 0.1f * wrong);
            _shapes.Rect(x - half - pad, y - _gap * 0.42f - pad, (half + pad) * 2, _gap * 0.84f + 2 * pad, frame);
            patch = Vector4.Lerp(_bg, (color * 0.5f) with { W = 1 }, 0.6f);
            labelColor = new Vector4(1, 1, 1, 1);
        }
        _shapes.Rect(x - half, y - _gap * 0.42f, half * 2, _gap * 0.84f, patch);
        _text.AddCentered(label, x, y, _fretPx, labelColor, face: 1);
        if (_technical && Settings.ShowFingers && note.Finger >= 0)
        {
            Span<char> f = [note.Finger == 0 ? 'T' : (char)('0' + note.Finger)];
            _text.AddCentered(f, x + half + _gap * 0.16f, y + _gap * 0.3f, _gap * 0.4f, Fade(new Vector4(0.55f, 0.75f, 1f, 1), past));
        }
    }

    private static bool Released(in Note note) =>
        note.Bend is { Length: > 1 } bend && bend[^1].Semitones < note.MaxBend - 0.25;

    /// <summary>Marks for one onset in the lane above the staff.</summary>
    private void GroupMarks(ChartData chart, double time, Technique marks, double bend, int nextIndex, ref bool pmOpen, ref bool ringOpen)
    {
        var x = X(time);
        var past = Past(time);
        var nextTime = nextIndex < chart.Notes.Length ? chart.Notes[nextIndex].Time : time + 1;
        var nextMarks = Technique.None;
        for (var k = nextIndex; k < chart.Notes.Length && chart.Notes[k].Time == nextTime; k++) nextMarks |= chart.Notes[k].Techniques;
        var px = _gap * 0.5f;
        var y = _markY;
        if (x < _left + _gap * 0.5f)
        {
            // Under the gutter: only keep spans going.
            pmOpen = (marks & Technique.PalmMute) != 0 && (nextMarks & Technique.PalmMute) != 0 && nextTime - time < 1.5;
            ringOpen = (marks & Technique.LetRing) != 0 && (nextMarks & Technique.LetRing) != 0 && nextTime - time < 1.5;
            if (pmOpen) _shapes.Dashed(_left, X(nextTime) - _gap * 0.2f, y, _gap * 0.18f, 1.5f, Fade(Mark, true));
            if (ringOpen) _shapes.Dashed(_left, X(nextTime) - _gap * 0.2f, y - _gap * 0.55f, _gap * 0.18f, 1.5f, Fade(Mark, true));
            return;
        }

        if (bend > 0)
        {
            var label = BendLabel(bend);
            _text.AddCentered(label, x + _gap * 1.0f, _markY - _gap * 0.15f, px, Fade(BendColor, past), face: 1);
        }

        {
            // Spans: "P.M." / "let ring" with a dashed line to the next onset while it continues.
            DrawSpan(ref pmOpen, (marks & Technique.PalmMute) != 0, (nextMarks & Technique.PalmMute) != 0 && nextTime - time < 1.5, "P.M.", y);
            DrawSpan(ref ringOpen, (marks & Technique.LetRing) != 0, (nextMarks & Technique.LetRing) != 0 && nextTime - time < 1.5, "let ring", y - _gap * 0.55f);

            void DrawSpan(ref bool open, bool has, bool continues, string text, float sy)
            {
                if (!has) { open = false; return; }
                var tx = x;
                if (!open) tx += _text.Add(text, x - _gap * 0.2f, sy - px * 0.6f, px * 0.9f, Fade(Mark, past), 1) - _gap * 0.15f;
                open = continues;
                if (continues) _shapes.Dashed(tx + _gap * 0.15f, X(nextTime) - _gap * 0.2f, sy, _gap * 0.18f, 1.5f, Fade(Mark, past));
                else _shapes.Rect(Math.Max(tx, x + _gap * 0.3f), sy - _gap * 0.15f, 1.5f, _gap * 0.3f, Fade(Mark, past));
            }
        }

        var other = Short(marks);
        if (other.Length > 0) _text.AddCentered(other, x, y - _gap * 1.1f, px, Fade(Mark, past), face: 1);

        // Vibrato (wavy line) and tremolo (slashes) right of the onset.
        if ((marks & (Technique.Vibrato | Technique.Tremolo)) != 0)
        {
            var sustain = 0.0;
            for (var k = nextIndex - 1; k >= 0 && chart.Notes[k].Time == time; k--) sustain = Math.Max(sustain, chart.Notes[k].Sustain);
            var x0 = x + _gap * 0.4f;
            var x1 = Math.Max(x0 + _gap * 0.9f, X(time + sustain));
            var vy = _markY + _gap * 0.45f;
            if ((marks & Technique.Vibrato) != 0)
            {
                var step = _gap * 0.22f;
                var up = true;
                for (var vx = x0; vx < x1; vx += step, up = !up)
                    _shapes.Line(vx, vy + (up ? 1 : -1) * _gap * 0.09f, Math.Min(x1, vx + step), vy - (up ? 1 : -1) * _gap * 0.09f, 1.6f, Fade(Mark, past));
            }
            else
                for (var k = 0; k < 3; k++)
                {
                    var tx = x0 + k * _gap * 0.22f;
                    _shapes.Line(tx, vy + _gap * 0.15f, tx + _gap * 0.2f, vy - _gap * 0.15f, 2f, Fade(Mark, past));
                }
        }
    }

    private static string Short(Technique t) =>
        (t & Technique.Tap) != 0 ? "T" : (t & Technique.PinchHarmonic) != 0 ? "P.H." : (t & Technique.Slap) != 0 ? "S" :
        (t & Technique.Pop) != 0 ? "P" : (t & Technique.Accent) != 0 ? ">" : (t & Technique.Staccato) != 0 ? "•" : "";

    /// <summary>A bend in the guitarist's words: semitones (the model's unit, Rocksmith's and Guitar Pro's) as steps, a full bend being 2.</summary>
    internal static string BendLabel(double semitones) => semitones switch
    {
        <= 0 => "",
        < 0.75 => "¼",
        < 1.5 => "½",
        < 2.5 => "full",
        < 3.5 => "1½",
        < 4.5 => "2",
        _ => "2½",
    };

    // ---------------- rhythm (technical) ----------------

    private void DrawRhythm(ChartData chart)
    {
        var onsets = chart.Onsets;
        if (onsets.Length == 0) return;
        var stem = Math.Max(1.5f, _gap * 0.07f);
        var length = _gap * 2f;
        var beamGap = _gap * 0.3f;
        var bottom = _stemTop + length;
        var to = TimeAt(_width + 50);
        for (var k = Math.Max(0, chart.FirstOnset(TimeAt(_left)) - 1); k < onsets.Length; k++)
        {
            var o = onsets[k];
            if (o.Time > to) break;
            var x = X(o.Time);
            if (x < _left) continue;
            var c = Fade(Dim, Past(o.Time));
            if (o.IsRest) { Rest(o, x, c); continue; }
            if (o.Value < 1) _shapes.Rect(x - stem / 2, o.Value >= 0.5 ? _stemTop + length * 0.5f : _stemTop, stem, o.Value >= 0.5 ? length * 0.5f : length, c);
            if (o.Dotted) _shapes.Rect(x + _gap * 0.22f, bottom - _gap * 0.55f, _gap * 0.14f, _gap * 0.14f, c);
            var beams = o.Beams;
            if (beams == 0) continue;
            var prev = k > 0 && Partner(onsets[k - 1], o);
            var nextOk = k + 1 < onsets.Length && Partner(o, onsets[k + 1]);
            if (nextOk)
            {
                var nb = onsets[k + 1].Beams;
                var x1 = X(onsets[k + 1].Time);
                for (var b = 0; b < Math.Min(beams, nb); b++) _shapes.Rect(x - stem / 2, bottom - b * beamGap - _gap * 0.16f, x1 - x + stem, _gap * 0.16f, c);
                for (var b = nb; b < beams; b++)   // this onset is shorter than the next: a stub toward it
                    _shapes.Rect(x - stem / 2, bottom - b * beamGap - _gap * 0.16f, Math.Min(_gap * 0.5f, (x1 - x) / 2), _gap * 0.16f, c);
            }
            if (prev)
            {
                var pb = onsets[k - 1].Beams;
                var x0 = X(onsets[k - 1].Time);
                for (var b = pb; b < beams; b++)   // shorter than the previous one: a stub back
                    if (!nextOk || onsets[k + 1].Beams <= b)
                        _shapes.Rect(x - Math.Min(_gap * 0.5f, (x - x0) / 2), bottom - b * beamGap - _gap * 0.16f, Math.Min(_gap * 0.5f, (x - x0) / 2) + stem / 2, _gap * 0.16f, c);
            }
            if (!prev && !nextOk)   // alone: flags
                for (var b = 0; b < beams; b++)
                    _shapes.Line(x, bottom - b * beamGap, x + _gap * 0.4f, bottom - b * beamGap - _gap * 0.45f, stem, c);
        }
    }

    private static bool Partner(in Onset a, in Onset b) => !a.IsRest && !b.IsRest && a.Beat == b.Beat && a.Beams > 0 && b.Beams > 0;

    private void Rest(in Onset o, float x, Vector4 c)
    {
        var mid = _stemTop + _gap;
        var x0 = x + _gap * 0.4f;
        if (o.Value >= 0.5)
        {
            // Whole: a block hanging under a line; half: sitting on it.
            _shapes.Rect(x0 - _gap * 0.35f, mid, _gap * 0.7f, 1.5f, c);
            _shapes.Rect(x0 - _gap * 0.25f, o.Value >= 1 ? mid : mid - _gap * 0.22f, _gap * 0.5f, _gap * 0.22f, c);
        }
        else if (o.Value >= 0.25)
        {
            var h = _gap * 0.25f;
            _shapes.Line(x0 - h * 0.5f, mid - h * 2, x0 + h * 0.5f, mid - h, 2, c);
            _shapes.Line(x0 + h * 0.5f, mid - h, x0 - h * 0.5f, mid, 2, c);
            _shapes.Line(x0 - h * 0.5f, mid, x0 + h * 0.5f, mid + h, 2, c);
        }
        else
        {
            var beams = (int)Math.Round(Math.Log2(0.25 / o.Value));
            _shapes.Line(x0 + _gap * 0.2f, mid - _gap * 0.5f, x0 - _gap * 0.1f, mid + _gap * 0.5f, 2, c);
            for (var b = 0; b < beams; b++)
                _shapes.Rect(x0 - _gap * 0.15f + b * _gap * 0.07f, mid - _gap * 0.5f + b * _gap * 0.3f, _gap * 0.17f, _gap * 0.17f, c);
        }
        if (o.Dotted) _shapes.Rect(x0 + _gap * 0.35f, mid - _gap * 0.1f, _gap * 0.13f, _gap * 0.13f, c);
    }

    public void Dispose()
    {
        _shapes.Dispose();
        _text.Dispose();
    }
}
