using System.Diagnostics;
using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// The 3D note highway (M8): the neck lies on the floor (frets across, time running away from the player), notes
/// fly toward the now line at their string's height and fret. The camera frames the frets of the passage being played,
/// close in where the hand stays put and pulled back where the notes wander, and has moved before the notes arrive
/// (<see cref="HighwayCamera"/>). Draws into a
/// <see cref="RenderTarget"/>; nothing allocates per frame.
/// </summary>
public sealed class HighwayView : IDisposable
{
    private const float StringGap = 0.2f, BaseY = 0.14f, Length = 42f;
    /// <summary>Where the fret markers lie: on the floor between the strings and the fret numbers.</summary>
    private const float MarkerZ = 0.3f, NumberZ = 0.64f;
    /// <summary>The camera's vertical field of view, and how much room is left past the nut at the picture's edge (for the bar numbers).</summary>
    private const float Fov = MathF.PI * 46 / 180, EdgeMargin = 0.45f;
    /// <summary>The fretboard in front of the strings, from just behind them to past the fret numbers. The distances in front
    /// of the strings are times the camera's zoom, so the board ends at the picture's edge however wide the picture is.</summary>
    private const float BoardNear = 0.84f, BoardFar = -0.06f;
    /// <summary>Neck shown on each side of the framed frets (world units), and how close and how far the camera may go.
    /// The closest still keeps the strings and the labels above the notes clear of the picture's middle.</summary>
    private const float FrameMargin = 0.55f, MinZoom = 0.6f, MaxZoom = 3f;
    private static ReadOnlySpan<int> MarkerFrets => [3, 5, 7, 9, 12, 15, 17, 19, 21, 24];
    private static readonly Vector3 Background = ViewColors.Background;
    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(0.25f, 1f, 0.7f));


    private readonly BoxBatch _opaque, _translucent;
    private readonly TextBatch _text;
    /// <summary>Technique marks drawn over the picture (bend arrows, vibrato waves), under the text.</summary>
    private readonly ShapeBatch _shapes;
    private readonly char[] _buffer = new char[128];
    private readonly HighwayCamera _camera = new();
    private float _camX, _camWidth = 4, _zoom = 1.1f;
    private Matrix4x4 _viewProj;
    private int _width, _height;
    private float _textScale;

    public ViewSettings Settings { get; set; } = new();
    /// <summary>The strings' colours (the theme's).</summary>
    public Fretbuzz.Ui.StringPalette Palette { get; set; } = Fretbuzz.Ui.StringPalette.Standard;
    /// <summary>Whether the part's name and the time are written into the picture (off where a bar around the view says them already).</summary>
    public bool ShowSongInfo { get; set; } = true;
    private static readonly Vector4 NumeralColor = new(1f, 0.85f, 0.4f, 1), ScaleColor = new(0.6f, 0.88f, 1f, 1);
    /// <summary>Detection results to show (hit flashes, missed notes greyed); null shows the chart only.</summary>
    public NoteResults? Results { get; set; }

    /// <summary>Seconds between the rings the note to play sends out while the song waits; how long a wrong attack flashes.</summary>
    private const double RingPeriod = 1.1, WrongFlash = 0.6;
    private float _neckCenter, _neckHalf = 10;
    private static readonly Vector4 HitColor = new(0.45f, 1f, 0.55f, 1), MissColor = new(0.55f, 0.16f, 0.15f, 1), MissFlash = new(1f, 0.15f, 0.1f, 1);
    /// <summary>How long a hit or miss effect lasts, from its verdict.</summary>
    private const double Effect = 0.45;
    /// <summary>How long a pending gem waits at the now line for its verdict.</summary>
    private const double Wait = 0.35;

    public HighwayView(Renderer renderer, Font font)
    {
        _opaque = new BoxBatch(renderer);
        _translucent = new BoxBatch(renderer, 16384);
        _text = new TextBatch(renderer, font);
        _shapes = new ShapeBatch(renderer, 4096);
    }

    private float Mirror => Settings.LeftHanded ? -1f : 1f;
    private float FretX(float fret) => Mirror * FretScale.Middle(fret);   // the middle of a fret's space
    private float FretLineX(float fret) => Mirror * FretScale.Wire(fret); // the fret wire (0 = nut)
    private float Speed => Math.Max(2f, Settings.NoteSpeed);
    private float Z(double noteTime, double now) => -(float)(noteTime - now) * Speed;
    private double Ahead => Length / Speed;

    private float StringY(int s, int strings) => BaseY + (Settings.LowStringOnTop ? strings - 1 - s : s) * StringGap;
    private Vector4 StringColor(int s, int strings) => Palette.Color(s, strings);

    /// <summary>Draws <paramref name="chart"/> at chart time <paramref name="time"/> into <paramref name="target"/>.</summary>
    public void Draw(RenderTarget target, int width, int height, ChartData chart, double time)
    {
        _width = width;
        _height = height;
        _textScale = height / 720f;
        target.Begin(width, height, Background);

        UpdateCamera(chart, time, (float)width / Math.Max(1, height));
        _opaque.Clear();
        _translucent.Clear();
        DrawNeck(chart, time);
        DrawHandPositions(chart, time);
        DrawScalePositions(chart, time);
        DrawBeats(chart, time);
        DrawChords(chart, time);
        DrawNotes(chart, time);
        _opaque.Draw(_viewProj, Light, Length * 0.55f, Length, Background);
        _translucent.Draw(_viewProj, Light, Length * 0.55f, Length, Background, translucent: true);
        DrawFretNumbers(chart, time);
        DrawHud(chart, time);
        _shapes.Flush(width, height);
        _text.Flush(width, height);
        target.End();
    }

    // ---------------- camera ----------------

    private void UpdateCamera(ChartData chart, double time, float aspect)
    {
        // Which frets are in the picture is the camera's business: a path planned for the chart (HighwayCamera).
        _camera.Update(chart, time);
        // The camera thinks in frets; the neck narrows up high, so the same frets are a narrower picture there.
        float low = FretScale.Wire(_camera.Low), high = FretScale.Wire(_camera.High);
        _camX = Mirror * (low + high) / 2;
        _camWidth = high - low;
        // Close enough that the framed frets (and a little neck on both sides) fill the picture's width at the strings.
        var wanted = _camWidth / 2 + FrameMargin;
        var zoom = wanted / HalfView(1, aspect);
        for (var i = 0; i < 3; i++) zoom *= wanted / HalfView(zoom, aspect);
        zoom = _zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        // Never show empty space past the nut (or past the neck's end): slide the picture along the neck instead, which
        // shows more frets at once low on the neck.
        var halfView = HalfView(zoom, aspect);
        var along = Mirror * _camX;
        along = MathF.Min(along, FretScale.Wire(NeckFrets(chart)) + EdgeMargin - halfView);
        along = MathF.Max(along, halfView - EdgeMargin);
        _camX = Mirror * along;
        var eye = new Vector3(_camX, 4.5f * zoom, 6.2f * zoom);
        // Looking far down the neck puts the strings near the bottom of the picture: none of it is left empty.
        var view = Matrix4x4.CreateLookAt(eye, new Vector3(_camX, 0.3f, -7.2f * zoom), Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(Fov, aspect, 0.1f, 120f);
        _viewProj = view * proj;
    }

    /// <summary>Half the picture's width at the strings for a zoom: from the strings' depth in front of the camera.</summary>
    private static float HalfView(float zoom, float aspect)
    {
        var depth = Vector3.Dot(new Vector3(0, BaseY - 4.5f * zoom, -6.2f * zoom), Vector3.Normalize(new Vector3(0, 0.3f - 4.5f * zoom, -13.4f * zoom)));
        return depth * MathF.Tan(Fov / 2) * aspect;
    }

    /// <summary>The frets the neck has: a whole guitar neck (24), or more when the chart goes higher.</summary>
    private static int NeckFrets(ChartData chart) => Math.Max(24, chart.MaxFret + 1);

    private bool Project(Vector3 world, out Vector2 screen, out float scale)
    {
        var clip = Vector4.Transform(new Vector4(world, 1), _viewProj);
        screen = default;
        scale = 0;
        if (clip.W <= 0.05f) return false;
        screen = new Vector2((clip.X / clip.W * 0.5f + 0.5f) * _width, (0.5f - clip.Y / clip.W * 0.5f) * _height);
        scale = 10f / clip.W;
        return screen.X > -100 && screen.X < _width + 100 && screen.Y > -100 && screen.Y < _height + 100;
    }

    // ---------------- static parts ----------------

    private void DrawNeck(ChartData chart, double time)
    {
        var frets = NeckFrets(chart);
        var mid = -Length / 2 + 0.5f;
        var half = Length / 2 + 0.5f;
        var neckCenter = _neckCenter = (FretLineX(0) + FretLineX(frets)) / 2;
        var neckHalf = _neckHalf = FretScale.Wire(frets) / 2 + 0.25f;
        _opaque.Add(new Vector3(neckCenter, -0.08f, mid), new Vector3(neckHalf, 0.05f, half), new Vector4(0.085f, 0.085f, 0.11f, 1));
        for (var f = 0; f <= frets; f++)
        {
            var c = f == 0 ? new Vector4(0.75f, 0.72f, 0.62f, 1) : f % 12 == 0 ? new Vector4(0.6f, 0.6f, 0.7f, 1) : new Vector4(0.32f, 0.32f, 0.4f, 1);
            _opaque.Add(new Vector3(FretLineX(f), -0.02f, mid), new Vector3(f == 0 ? 0.05f : 0.015f, 0.012f, half), c);
        }
        // The fret markers: a faint lane on the usual frets all the way down the highway.
        foreach (var f in MarkerFrets)
        {
            if (f > frets) break;
            _opaque.Add(new Vector3(FretX(f), -0.028f, mid), new Vector3(FretScale.Width(f) / 2 - 0.02f, 0.004f, half), new Vector4(0.11f, 0.11f, 0.145f, 1));
        }
        // Where the hand is looked for, the neck itself: a fretboard in front of the strings with its fret wires and
        // inlays (two on the octaves), and every wire standing up behind the strings as a fret bar, with the inlays
        // between the strings as on a real fretboard.
        float near = BoardNear * _zoom, markerZ = MarkerZ * _zoom;
        float boardZ = (near + BoardFar) / 2, boardHalf = (near - BoardFar) / 2;
        var top = BaseY + (chart.Strings - 1) * StringGap + 0.09f;
        Vector4 wood = new(0.2f, 0.125f, 0.085f, 1), wire = new(0.78f, 0.78f, 0.82f, 1), bone = new(0.9f, 0.87f, 0.76f, 1), inlay = new(0.86f, 0.86f, 0.9f, 1);
        _opaque.Add(new Vector3(neckCenter, -0.03f, boardZ), new Vector3(neckHalf, 0.03f, boardHalf), wood);
        for (var f = 0; f <= frets; f++)
        {
            var w = f == 0 ? 0.05f : 0.022f;
            _opaque.Add(new Vector3(FretLineX(f), 0.008f, boardZ), new Vector3(w, 0.014f, boardHalf), f == 0 ? bone : wire);
            _opaque.Add(new Vector3(FretLineX(f), top / 2, 0), new Vector3(w * 0.7f, top / 2, 0.014f), f == 0 ? bone : wire);
        }
        // Gaps between strings for the inlays: the middle one, and a quarter in from each side for the octaves' pairs.
        var gaps = chart.Strings - 2;
        int single = gaps / 2, pair = (int)Math.Round(gaps * 0.25, MidpointRounding.ToZero);
        foreach (var f in MarkerFrets)
        {
            if (f > frets) break;
            var x = FretX(f);
            var w = FretScale.Width(f);
            var r = 0.12f * MathF.Min(1, w);
            var size = new Vector3(r, 0.004f, r);
            if (f % 12 == 0)
            {
                _opaque.Add(new Vector3(x - 0.22f * w, 0.002f, markerZ), size, inlay, shape: BoxShape.FloorDisc);
                _opaque.Add(new Vector3(x + 0.22f * w, 0.002f, markerZ), size, inlay, shape: BoxShape.FloorDisc);
            }
            else _opaque.Add(new Vector3(x, 0.002f, markerZ), size, inlay, shape: BoxShape.FloorDisc);
            if (gaps < 0) continue;
            var dot = MathF.Min(0.065f, 0.09f * w);
            if (f % 12 == 0)
            {
                Dot(x, GapY(pair, chart.Strings), dot, inlay);
                Dot(x, GapY(gaps - pair, chart.Strings), dot, inlay);
            }
            else Dot(x, GapY(single, chart.Strings), dot, inlay);
        }
        // The strings at the now line, pulled where a bend or a vibrato pushes them.
        Span<Vector2> pulls = stackalloc Vector2[chart.Strings];
        StringPulls(chart, time, pulls);
        float start = -0.25f, end = FretScale.Wire(frets) + 0.25f; // along the neck from the nut, as the neck box
        for (var s = 0; s < chart.Strings; s++)
        {
            var thick = 0.010f + 0.010f * (chart.Strings - 1 - s) / Math.Max(1, chart.Strings - 1) * (chart.Strings > 1 ? 1 : 0) + 0.004f;
            var y = StringY(s, chart.Strings);
            var color = StringColor(s, chart.Strings);
            var (finger, lift) = (pulls[s].X, pulls[s].Y);
            if (lift == 0)
            {
                _opaque.Add(new Vector3(neckCenter, y, 0), new Vector3(neckHalf, thick, thick), color, glow: 0.35f);
                continue;
            }
            // A pushed string runs straight from the nut to the finger and from the finger to the bridge (past the neck's end).
            StringPiece(start, 0, y, 0, 0, thick, color);
            StringPiece(0, finger, y, 0, lift, thick, color);
            StringPiece(finger, end, y, lift, lift * (FretScale.Bridge - end) / (FretScale.Bridge - finger), thick, color);
        }
    }

    /// <summary>A straight piece of a string between two places along the neck (from the nut), lifted <paramref name="lift0"/> → <paramref name="lift1"/>.</summary>
    private void StringPiece(float along0, float along1, float y, float lift0, float lift1, float thick, Vector4 color)
    {
        var half = (along1 - along0) / 2;
        if (half <= 0) return;
        var slope = (lift1 - lift0) / (along1 - along0);
        // The slope is per unit along the neck; a left-handed neck runs the other way in x. A tilted box is thinner
        // across its path: thicken it back (the slopes are gentle, this only matters at the first fret).
        _opaque.Add(new Vector3(Mirror * (along0 + half), y + (lift0 + lift1) / 2, 0), new Vector3(half + thick * MathF.Abs(slope), thick * MathF.Sqrt(1 + slope * slope), thick),
            color, glow: 0.35f, slopeY: Mirror * slope);
    }

    /// <summary>How long a string takes to settle once a bent or shaken note ends.</summary>
    private const double StringRelease = 0.08;

    /// <summary>
    /// Where each string is pushed at the now line: (the finger's place along the neck from the nut, the lift), from
    /// the latest note on the string while it bends or shakes; the lift is where its tail is at the line, so the tail
    /// runs into the string's corner. Once the note ends the string settles over <see cref="StringRelease"/>. Open
    /// strings aren't pushed. A lift of 0: a straight string. A string in the way of a bend is pushed along.
    /// </summary>
    private void StringPulls(ChartData chart, double time, Span<Vector2> pulls)
    {
        pulls.Clear();
        Span<int> latest = stackalloc int[pulls.Length];
        latest.Fill(-1);
        for (var i = chart.FirstNote(time); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time) break;
            if ((uint)note.String < (uint)latest.Length) latest[note.String] = i; // notes come in time order: the last one wins
        }
        for (var s = 0; s < pulls.Length; s++)
        {
            if (latest[s] < 0) continue;
            ref readonly var note = ref chart.Notes[latest[s]];
            if (note.Fret <= 0 || (note.MaxBend <= 0 && !note.Has(Technique.Vibrato))) continue;
            var end = note.Time + note.Sustain;
            var settle = time <= end ? 1 : 1 - Ease((time - end) / StringRelease);
            if (settle <= 0) continue;
            var x = FretX(note.Fret);
            var p = TailPoint(note, x, 0, Math.Min(time, end));
            pulls[s] = new Vector2(Mirror * p.X, p.Y * (float)settle);
        }
        // A string pushed far enough reaches the next one and takes it along (bends push up, toward the next row),
        // as the fingers behind a bend do on a guitar; that one may push the next in turn.
        for (var row = 0; row + 1 < pulls.Length; row++)
        {
            int s = RowString(row, pulls.Length), next = RowString(row + 1, pulls.Length);
            var needed = pulls[s].Y - StringGap + PushedGap;
            if (needed > 0 && needed > pulls[next].Y && pulls[next].Y == 0) pulls[next] = new Vector2(pulls[s].X, needed);
        }
    }

    /// <summary>How close a bent string comes to the string it pushes along.</summary>
    private const float PushedGap = 0.06f;

    /// <summary>The string on row <paramref name="row"/> from the bottom (the inverse of <see cref="StringY"/>).</summary>
    private int RowString(int row, int strings) => Settings.LowStringOnTop ? strings - 1 - row : row;

    /// <summary>The height halfway between strings <paramref name="gap"/> and <paramref name="gap"/> + 1.</summary>
    private float GapY(int gap, int strings) => (StringY(gap, strings) + StringY(gap + 1, strings)) / 2;

    /// <summary>A round inlay standing just behind the strings.</summary>
    private void Dot(float x, float y, float r, Vector4 color) =>
        _opaque.Add(new Vector3(x, y, -0.03f), new Vector3(r, r, 0.004f), color, shape: BoxShape.Disc);

    private void DrawHandPositions(ChartData chart, double time)
    {
        var hands = chart.HandPositions;
        var start = Math.Max(0, ChartData.LowerBound(hands, time, static h => h.Time) - 1);
        for (var i = start; i < hands.Length; i++)
        {
            var h = hands[i];
            if (h.Time > time + Ahead) break;
            var end = i + 1 < hands.Length ? hands[i + 1].Time : time + Ahead;
            var from = Math.Max(h.Time, time);
            var to = Math.Min(end, time + Ahead);
            if (to <= from) continue;
            var z0 = Z(from, time);
            var z1 = Z(to, time);
            var x0 = FretLineX(h.Fret - 1);
            var x1 = FretLineX(h.Fret - 1 + Math.Max(1, h.Width));
            _translucent.Add(new Vector3((x0 + x1) / 2, -0.012f, (z0 + z1) / 2), new Vector3(MathF.Abs(x1 - x0) / 2, 0.004f, (z0 - z1) / 2),
                new Vector4(0.35f, 0.55f, 1f, 0.16f));
        }
    }

    /// <summary>
    /// The scale of the passage being played, on the strings at the now line (<see cref="ScalePhrase.Positions"/>): a
    /// dashed outline of a note on every fret of the scale (gold on its root), so a note of the scale lands inside one.
    /// Fades in a second before the passage. A passage that moves along the neck shows the frets around the hand only
    /// (the hand position a moment ahead, so the outlines are there before the notes).
    /// </summary>
    private void DrawScalePositions(ChartData chart, double time)
    {
        const double FadeIn = 1.0, FadeOut = 0.4;
        if (Settings.Theory == TheoryLabels.Off || !Settings.ScalePositions) return;
        var p = chart.Theory.PhraseAt(time - FadeOut, ahead: FadeIn + FadeOut);
        if (p < 0) return;
        var phrase = chart.Theory.Phrases[p];
        var fade = (float)Math.Clamp(Math.Min((time - phrase.Start + FadeIn) / 0.5, (phrase.End + FadeOut - time) / FadeOut), 0, 1);
        if (fade <= 0) return;
        var capo = chart.Track.Capo;
        int from = 0, to = int.MaxValue;
        if (phrase.Wanders && chart.HandAt(time + 0.5) is { } hand)
        {
            from = hand.Fret - 1;
            to = hand.Fret + Math.Max(4, hand.Width);
        }
        foreach (var position in phrase.Positions)
        {
            if (position.String >= chart.Strings) continue;
            if (position.Fret > capo && (position.Fret < from || position.Fret > to)) continue;
            // A note's size, a little bigger so the note fits inside; an open string: a short one just behind the nut.
            const float Margin = 0.02f;
            float x, halfX;
            if (position.Fret > capo)
            {
                x = FretX(position.Fret);
                halfX = FretScale.Width(position.Fret) * 0.4f + Margin;
            }
            else
            {
                x = FretLineX(capo) - Mirror * 0.14f;
                halfX = 0.1f;
            }
            var color = position.Root ? new Vector4(NumeralColor.X, NumeralColor.Y, NumeralColor.Z, 0.95f * fade) : new Vector4(1, 1, 1, 0.7f * fade);
            DashedOutline(x, StringY(position.String, chart.Strings), halfX, 0.078f, color); // no taller than a note: a gap stays between strings
        }
    }

    /// <summary>A dashed rectangle standing across the strings at the now line, in front of where the notes land.</summary>
    private void DashedOutline(float x, float y, float halfX, float halfY, Vector4 color)
    {
        const float Z = 0.16f, Line = 0.009f, Dash = 0.05f, Glow = 0.6f;
        // Across: dashes with gaps as long, starting and ending on a dash so the corners are drawn.
        var across = Math.Max(2, (int)MathF.Round(halfX * 2 / (Dash * 2))) * 2 - 1;
        var piece = halfX * 2 / across;
        for (var i = 0; i < across; i += 2)
        {
            var cx = x - halfX + piece * (i + 0.5f);
            _translucent.Add(new Vector3(cx, y + halfY, Z), new Vector3(piece / 2, Line, Line), color, glow: Glow);
            _translucent.Add(new Vector3(cx, y - halfY, Z), new Vector3(piece / 2, Line, Line), color, glow: Glow);
        }
        // Up the sides: a dash at each corner (the middle left open).
        var side = halfY * 0.6f;
        foreach (var sx in (ReadOnlySpan<float>)[x - halfX, x + halfX])
        {
            _translucent.Add(new Vector3(sx, y + halfY - side / 2, Z), new Vector3(Line, side / 2, Line), color, glow: Glow);
            _translucent.Add(new Vector3(sx, y - halfY + side / 2, Z), new Vector3(Line, side / 2, Line), color, glow: Glow);
        }
    }

    private void DrawBeats(ChartData chart, double time)
    {
        var frets = NeckFrets(chart);
        var neckCenter = (FretLineX(0) + FretLineX(frets)) / 2;
        var neckHalf = FretScale.Wire(frets) / 2 + 0.25f;
        for (var i = chart.FirstBeat(time); i < chart.Beats.Length; i++)
        {
            var b = chart.Beats[i];
            if (b.Time > time + Ahead) break;
            if (b.Time < time - 0.15) continue;
            var z = Z(b.Time, time);
            var down = b.IsDownbeat;
            _opaque.Add(new Vector3(neckCenter, -0.018f, z), new Vector3(neckHalf, 0.006f, down ? 0.04f : 0.015f),
                down ? new Vector4(0.42f, 0.42f, 0.52f, 1) : new Vector4(0.22f, 0.22f, 0.28f, 1));
            if (down && b.Time > time && Project(new Vector3(FretLineX(0) - Mirror * 0.7f, 0, z), out var p, out var scale))
            {
                b.Measure.TryFormat(_buffer, out var n);
                _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, Math.Clamp(16 * scale, 8, 22) * _textScale, new Vector4(0.6f, 0.6f, 0.7f, 0.9f));
            }
        }
    }

    // ---------------- chords and notes ----------------

    private void DrawChords(ChartData chart, double time)
    {
        for (var c = chart.FirstChord(time); c < chart.Chords.Length; c++)
        {
            var chord = chart.Chords[c];
            if (chord.Time > time + Ahead) break;
            if (chord.Time < time - 0.1) continue;
            var (minF, maxF, minS, maxS) = chart.ChordFrames[c];
            float x0, x1;
            if (maxF < 0)
            {
                var hand = chart.HandAt(chord.Time);
                x0 = FretLineX((hand?.Fret ?? 1) - 1);
                x1 = FretLineX((hand?.Fret ?? 1) - 1 + Math.Max(4, hand?.Width ?? 4));
            }
            else
            {
                x0 = FretLineX(minF - 1);
                x1 = FretLineX(maxF);
            }
            var y0 = StringY(minS, chart.Strings);
            var y1 = StringY(maxS, chart.Strings);
            var z = Z(chord.Time, time);
            var dense = (chord.Style & ChordStyle.HighDensity) != 0;
            var center = new Vector3((x0 + x1) / 2, (y0 + y1) / 2, z);
            var half = new Vector3(MathF.Abs(x1 - x0) / 2 + 0.06f, MathF.Abs(y1 - y0) / 2 + 0.12f, 0.05f);
            _translucent.Add(center, half, dense ? new Vector4(0.85f, 0.85f, 1f, 0.22f) : new Vector4(0.9f, 0.9f, 1f, 0.1f));
            // Frame edges.
            var edge = new Vector4(0.9f, 0.9f, 1f, 1f);
            _opaque.Add(center with { Y = center.Y - half.Y }, new Vector3(half.X, 0.012f, 0.05f), edge, glow: 0.4f);
            _opaque.Add(center with { Y = center.Y + half.Y }, new Vector3(half.X, 0.012f, 0.05f), edge, glow: 0.4f);
            if (Settings.Theory != TheoryLabels.Off && !chart.ChordRepeats[c] && chord.Time > time && chart.Theory.ChordNames[c] is { Length: > 0 } name
                && Project(center with { Y = center.Y + half.Y + 0.25f }, out var p, out var scale))
            {
                var size = Math.Clamp(26 * scale, 10, 40) * _textScale;
                _text.AddCentered(name, p.X, p.Y, size, new Vector4(1, 1, 1, 1), face: 1);
                if (Settings.Theory == TheoryLabels.NamesAndNumerals && chart.Theory.ChordNumerals[c] is { Length: > 0 } numeral)
                    _text.Add(numeral, p.X + _text.Font.Width(name, size, 1) / 2 + size * 0.2f, p.Y - size * 0.4f, size * 0.62f, NumeralColor, face: 1);
            }
        }
    }

    private void DrawNotes(ChartData chart, double time)
    {
        var strings = chart.Strings;
        for (var i = chart.FirstNote(time); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time + Ahead) break;
            var end = note.Time + note.Sustain;
            var results = Results is { } r && ReferenceEquals(r.Chart, chart) && chart.GroupOfNote[i] >= 0 ? r : null;
            var state = results?.State[i];
            var age = time - note.Time;
            var judgedAge = results is null ? double.NaN : time - results.JudgedAt[i];
            // Waiting for the notes: the note to play stays at the line until it is played; nothing else lingers
            // there (notes the song passes without judging them are no misses).
            var expected = results is { Next: >= 0 } && chart.GroupOfNote[i] == results.Next && state == NoteState.Pending;
            var keep = state switch
            {
                null => 0.12,
                NoteState.Pending => expected ? double.MaxValue : results!.Next >= 0 ? 0.12 : Wait,
                _ => judgedAge < Effect ? double.MaxValue : 0,
            };
            if (age > keep && (note.Sustain < 0.05 || end < time)) continue;
            var dense = note.Chord >= 0 && note.Chord < chart.Chords.Length && (chart.Chords[note.Chord].Style & ChordStyle.HighDensity) != 0;
            var color = note.Has(Technique.Mute) ? new Vector4(0.55f, 0.55f, 0.6f, 1) : StringColor(note.String, strings);
            if (state == NoteState.Miss) color = MissColor;
            var y = StringY(note.String, strings);
            float x, halfX;
            if (note.Fret == 0)
            {
                var hand = chart.HandAt(note.Time);
                var a = FretLineX((hand?.Fret ?? 1) - 1);
                var b = FretLineX((hand?.Fret ?? 1) - 1 + Math.Max(4, hand?.Width ?? 4));
                x = (a + b) / 2;
                halfX = MathF.Abs(b - a) / 2 - 0.05f;
            }
            else
            {
                x = FretX(note.Fret);
                halfX = FretScale.Width(note.Fret) * 0.4f;
            }

            if (note.Sustain >= 0.05 && end > time)
            {
                var technique = results?.Technique[i] ?? NoteState.Pending;
                var tail = technique switch
                {
                    NoteState.Miss => MissColor,
                    NoteState.Hit => Vector4.Lerp(color, HitColor, 0.6f),
                    _ => color,
                };
                DrawTail(note, x, y, tail, time);
            }
            if (state is NoteState.Hit or NoteState.Miss && age >= 0)
            {
                if (judgedAge is >= 0 and < Effect) JudgedEffect(state == NoteState.Hit, x, y, halfX, color, (float)(judgedAge / Effect), age);
                continue;
            }
            if (expected)
            {
                ExpectedNote(i, note, results!, x, y, halfX, color, time);
                continue;
            }
            if (dense || age > keep) continue;

            var z = Z(Math.Max(note.Time, time), time);
            var glow = MathF.Max(0, 1 - MathF.Abs((float)(note.Time - time)) / 0.12f);
            var halfY = note.Has(Technique.Harmonic) || note.Has(Technique.PinchHarmonic) ? 0.13f : 0.085f;
            if (note.Has(Technique.Ghost)) halfX *= 0.7f;
            _opaque.Add(new Vector3(x, y, z), new Vector3(halfX, note.Fret == 0 ? halfY * 0.6f : halfY, 0.14f), color, glow: glow);
            if (note.Fret > 0 && note.Time > time) // a faint line on the floor ties the gem to its fret while it flies
                _translucent.Add(new Vector3(x, -0.012f, z), new Vector3(halfX, 0.003f, 0.012f), color with { W = 0.3f });
            if (note.Time > time) Labels(note, x, y, z, time);
        }
    }

    /// <summary>
    /// The verdict's effect at the now line (<paramref name="k"/>: 0 → 1 over <see cref="Effect"/>). A hit: the gem
    /// flares white in its string colour and a green burst grows from its fret, the string lights up. A miss: a red
    /// flash and the gem, dimmed, slides on past the line.
    /// </summary>
    private void JudgedEffect(bool hit, float x, float y, float halfX, Vector4 color, float k, double age)
    {
        var fade = (1 - k) * (1 - k);
        if (hit)
        {
            if (k < 0.35f)
            {
                var g = k / 0.35f;
                _opaque.Add(new Vector3(x, y, 0), new Vector3(halfX * (1 - 0.3f * g), 0.085f * (1 - 0.5f * g), 0.14f), Vector4.Lerp(new Vector4(1, 1, 1, 1), color, g), glow: 1);
            }
            _translucent.Add(new Vector3(x, y, 0), new Vector3(halfX * (1.1f + 0.9f * k), 0.12f + 0.35f * k, 0.12f + 0.12f * k), HitColor with { W = 0.85f * fade }, glow: 1);
            _translucent.Add(new Vector3(x, -0.005f, 0), new Vector3(halfX * (1.2f + 0.6f * k), 0.006f, 0.3f + 0.4f * k), HitColor with { W = 0.6f * fade }, glow: 1);
            _opaque.Add(new Vector3(x, y, 0), new Vector3(halfX * 1.25f, 0.03f, 0.03f), Vector4.Lerp(HitColor, color, k), glow: 1 - k);
        }
        else
        {
            _translucent.Add(new Vector3(x, y, 0), new Vector3(halfX * (1.05f + 0.3f * k), 0.12f + 0.1f * k, 0.12f), MissFlash with { W = 0.9f * fade }, glow: 1);
            _opaque.Add(new Vector3(x, y, 0), new Vector3(halfX * 1.25f, 0.03f, 0.03f), MissFlash, glow: 1 - k);
            _opaque.Add(new Vector3(x, y - 0.4f * k * k, (float)age * Speed), new Vector3(halfX * 0.9f, 0.07f, 0.12f), MissColor);
        }
    }

    /// <summary>
    /// The note to play while the song waits for it: its own colour and size (a washed-out, swollen gem hid which string
    /// it was on), a crisp outline that sends rings outward while the song stands still, and its whole string lit at
    /// the line. A wrong attack flashes the outline of every note of it that wasn't heard (on a chord, the string that
    /// is missing), the others stay calm. Its fret number and techniques above it.
    /// </summary>
    private void ExpectedNote(int index, in Note note, NoteResults r, float x, float y, float halfX, Vector4 color, double time)
    {
        var z = Z(Math.Max(note.Time, time), time);
        var atLine = note.Time <= time + 0.02;
        // The song's time stands still while it waits: the rings run on the wall clock.
        var wall = NoteResults.WallNow;
        var phase = (float)(wall % RingPeriod / RingPeriod);
        var wrongAgo = wall - r.WrongAt;
        var wrong = wrongAgo is >= 0 and < WrongFlash && !r.HeardInWrong(index) ? (float)(1 - wrongAgo / WrongFlash) : 0;
        var halfY = note.Has(Technique.Harmonic) || note.Has(Technique.PinchHarmonic) ? 0.13f : 0.085f;
        if (note.Fret == 0) halfY *= 0.6f;
        // Saturated: lighter shades of the string colours look alike (pale orange, pale yellow, pale pink).
        var bright = color with { W = 1 };
        _opaque.Add(new Vector3(x, y, z), new Vector3(halfX, halfY, 0.14f), color, glow: 0.25f); // glow whitens: little of it
        if (atLine)
        {
            // The string to play on, lit end to end, and the fret under the note.
            _opaque.Add(new Vector3(_neckCenter, y, 0.001f), new Vector3(_neckHalf, 0.032f, 0.032f), bright, glow: 0.2f);
            _translucent.Add(new Vector3(x, -0.005f, 0), new Vector3(halfX * 1.2f, 0.006f, 0.5f), color with { W = 0.55f }, glow: 0.3f);
            // The outline, and while the song waits a ring leaving it every RingPeriod.
            Outline(x, y, 0.16f, halfX, halfY, 0.05f, 0.026f, bright, _opaque, 0.2f);
            if (r.Waiting)
                Outline(x, y, 0.16f, halfX, halfY, 0.05f + 0.25f * phase, 0.02f, color with { W = 0.9f * (1 - phase) * (1 - phase) }, _translucent, 0.2f);
            if (wrong > 0)
            {
                var amber = new Vector4(1f, 0.62f, 0.12f, 1);
                Outline(x, y, 0.17f, halfX, halfY, 0.07f + 0.1f * (1 - wrong), 0.03f, amber with { W = wrong }, _translucent, 0.4f);
                _translucent.Add(new Vector3(_neckCenter, y, 0.002f), new Vector3(_neckHalf, 0.045f, 0.045f), amber with { W = 0.8f * wrong }, glow: 0.4f);
            }
        }
        if (!Project(new Vector3(x, y + 0.24f, z), out var p, out var scale)) return;
        var px = Math.Clamp(26 * scale, 14, 40) * _textScale * (atLine ? 1.2f : 1);
        var white = new Vector4(1, 1, 1, 1);
        if (note.Fret > 0 || atLine)
        {
            note.Fret.TryFormat(_buffer, out var n);
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, px, white, face: 1);
        }
        TechniqueMarks(note, p.X, p.Y - px * 1.05f, px);
    }

    /// <summary>A rectangle's outline in the strings' plane: four thin bars <paramref name="pad"/> outside the box.</summary>
    private static void Outline(float x, float y, float z, float halfX, float halfY, float pad, float thick, Vector4 color, BoxBatch batch, float glow)
    {
        float w = halfX + pad, h = halfY + pad;
        batch.Add(new Vector3(x, y + h, z), new Vector3(w + thick, thick, thick), color, glow: glow);
        batch.Add(new Vector3(x, y - h, z), new Vector3(w + thick, thick, thick), color, glow: glow);
        batch.Add(new Vector3(x - w, y, z), new Vector3(thick, h, thick), color, glow: glow);
        batch.Add(new Vector3(x + w, y, z), new Vector3(thick, h, thick), color, glow: glow);
    }

    /// <summary>
    /// A sustained note's tail: one continuous path from the gem back along the sustain, drawn as boxes laid end to
    /// end and sheared so each one ends where the next begins. Slides ease out of the fret and into the target along
    /// the (narrowing) neck, bends lift the tail along their curve, vibrato swells into a smooth wave, tremolo breaks
    /// the tail into dashes. A soft glow runs under it.
    /// </summary>
    private void DrawTail(in Note note, float x, float y, Vector4 color, double time)
    {
        var from = Math.Max(note.Time, time);
        var to = Math.Min(note.Time + note.Sustain, time + Ahead);
        if (to <= from) return;
        var tailColor = color * new Vector4(0.75f, 0.75f, 0.75f, 1);
        var halo = color with { W = 0.16f };
        var slides = (note.SlideTo >= 0 ? note.SlideTo : note.UnpitchedSlideTo) > 0;
        var vibrato = note.Has(Technique.Vibrato);
        var tremolo = note.Has(Technique.Tremolo);
        var curved = slides || note.MaxBend > 0 || vibrato;
        // Short enough pieces that a curve looks like one: ~18 to a vibrato's wave, 50 a second on a bend or a slide.
        var step = vibrato ? 0.01 : curved ? 0.02 : tremolo ? TremoloDash / 2 : to - from;
        var count = (int)Math.Ceiling((to - from) / step - 1e-6);
        if (count > MaxTailPieces) step = (to - from) / (count = MaxTailPieces);
        var t0 = from;
        var p0 = TailPoint(note, x, y, t0);
        var z0 = Z(t0, time);
        for (var k = 0; k < count; k++)
        {
            var t1 = k == count - 1 ? to : from + (k + 1) * step;
            var p1 = TailPoint(note, x, y, t1);
            var z1 = Z(t1, time);
            // Tremolo: dashes fixed to the note, so they scroll with it.
            if (!tremolo || (int)(((t0 + t1) / 2 - note.Time) / TremoloDash) % 2 == 0)
            {
                var dz = MathF.Min(-1e-4f, z1 - z0);
                var skewX = (p1.X - p0.X) / dz;
                var skewY = (p1.Y - p0.Y) / dz;
                // A box sheared sideways is thinner across its path: widen it back (up to a point).
                var width = 0.07f * MathF.Min(2.5f, MathF.Sqrt(1 + skewX * skewX));
                var center = new Vector3((p0 + p1) / 2, (z0 + z1) / 2);
                var half = -dz / 2;
                _opaque.Add(center, new Vector3(width, 0.03f, half + 0.003f), tailColor, skewX, skewY: skewY);
                _translucent.Add(center with { Y = center.Y - 0.02f }, new Vector3(width * 2.2f, 0.008f, half), halo, skewX, glow: 0.6f, skewY: skewY);
            }
            (t0, p0, z0) = (t1, p1, z1);
        }
    }

    private const double TremoloDash = 0.045;
    /// <summary>How far a vibrato pushes the string at its widest (a bend of a semitone lifts it 0.16).</summary>
    private const float VibratoLift = 0.055f;
    private const int MaxTailPieces = 600;

    /// <summary>Where a tail is (x, y) at chart time <paramref name="t"/>: the gem's place, moved by the slide, the bend and the vibrato
    /// (also where the string at the now line is pushed to, <see cref="StringPulls"/>).</summary>
    private Vector2 TailPoint(in Note note, float x, float y, double t)
    {
        var since = t - note.Time;
        var slideTo = note.SlideTo >= 0 ? note.SlideTo : note.UnpitchedSlideTo;
        if (slideTo > 0 && note.Sustain > 0)
        {
            var e = (float)SlideEase(since / note.Sustain);
            // Along the neck in frets, so the slide covers the wide low frets as a real one does.
            x = note.Fret > 0 ? FretX(note.Fret + (slideTo - note.Fret) * e) : x + (FretX(slideTo) - x) * e;
        }
        if (note.Has(Technique.Vibrato))
        {
            // Swells in over a fifth of a second, as a hand starts shaking.
            var swell = (float)Ease(since / 0.2);
            var phase = (float)(since * Math.PI * 2 * 5.5);
            x += Mirror * swell * 0.075f * MathF.Sin(phase);
            // and pushes the string a little up and back (a string is only ever pushed one way), as the string at the line shows.
            y += swell * VibratoLift * 0.5f * (1 - MathF.Cos(phase));
        }
        return new Vector2(x, y + (float)BendAt(note, t) * 0.16f);
    }

    /// <summary>A slide's progress (0 → 1) over its sustain: a moment on the fret, a smooth glide, a moment on the target.</summary>
    internal static double SlideEase(double u)
    {
        var v = Math.Clamp((u - 0.08) / 0.84, 0, 1);
        return v * v * v * (v * (6 * v - 15) + 10);
    }

    /// <summary>Smoothstep: 0 → 1 easing in and out, flat at both ends.</summary>
    private static double Ease(double u)
    {
        u = Math.Clamp(u, 0, 1);
        return u * u * (3 - 2 * u);
    }

    /// <summary>
    /// The bend in semitones at <paramref name="time"/>: eased between the chart's points (a string rises and settles,
    /// it doesn't move in straight lines). A bend whose first point comes after the attack rises to it over a moment
    /// before; a bend without a curve rises to its largest value early in the sustain.
    /// </summary>
    internal static double BendAt(in Note note, double time)
    {
        if (note.Bend is not { Length: > 0 } bend)
            return note.MaxBend <= 0 ? 0 : note.MaxBend * Ease((time - note.Time) / Math.Max(1e-3, Math.Min(0.15, note.Sustain / 3)));
        var first = bend[0];
        if (time <= first.Time)
        {
            if (first.Time <= note.Time + 1e-3) return first.Semitones;
            var rise = Math.Min(0.12, first.Time - note.Time);
            return first.Semitones * Ease((time - (first.Time - rise)) / rise);
        }
        for (var i = 1; i < bend.Length; i++)
            if (time <= bend[i].Time)
            {
                var a = bend[i - 1];
                var b = bend[i];
                return a.Semitones + (b.Semitones - a.Semitones) * Ease((time - a.Time) / Math.Max(1e-6, b.Time - a.Time));
            }
        return bend[^1].Semitones;
    }

    /// <summary>Fret number and technique marks above an approaching gem.</summary>
    private void Labels(in Note note, float x, float y, float z, double time)
    {
        if (note.Time - time > 3.5) return;
        if (!Project(new Vector3(x, y + 0.2f, z), out var p, out var scale)) return;
        var px = Math.Clamp(22 * scale, 11, 34) * _textScale;
        var white = new Vector4(1, 1, 1, 0.95f);
        if (Settings.ShowFretNumbersOnNotes && note.Fret > 0)
        {
            note.Fret.TryFormat(_buffer, out var n);
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, px, white, face: 1);
        }
        TechniqueMarks(note, p.X, p.Y - px * 1.05f, px);
    }

    private static readonly Vector4 MarkColor = new(1f, 0.85f, 0.35f, 1), BendColor = new(0.6f, 0.9f, 1f, 1);

    /// <summary>
    /// A note's technique marks stacked upward from <paramref name="y"/> (centre of the lowest row) over
    /// <paramref name="x"/>: its letter mark (PM, h, /...), a bend arrow with the amount ("full", "½"), a vibrato
    /// wave, tremolo slashes. <paramref name="px"/>: the fret number's size.
    /// </summary>
    private void TechniqueMarks(in Note note, float x, float y, float px)
    {
        var size = px * 0.85f;
        var row = px * 0.95f;
        var thick = MathF.Max(1.5f, size * 0.12f);
        var mark = Mark(note);
        if (mark.Length > 0) { _text.AddCentered(mark, x, y, size, MarkColor, face: 1); y -= row; }
        if (note.MaxBend > 0)
        {
            var amount = BendAmount(note.MaxBend);
            var textWidth = _text.Font.Width(amount, size, 1);
            float icon = size * 0.7f, gap = size * 0.12f;
            var left = x - (icon + gap + textWidth) / 2;
            // A string pushed up: right along the fret, then curving up into the head.
            float x0 = left, y0 = y + size * 0.42f, x1 = left + icon * 0.75f, y1 = y - size * 0.2f, head = size * 0.3f;
            float px0 = x0, py0 = y0;
            for (var i = 1; i <= 8; i++)
            {
                var t = i / 8f;
                var u = 1 - t;
                float qx = u * u * x0 + 2 * u * t * x1 + t * t * x1, qy = u * u * y0 + 2 * u * t * y0 + t * t * y1;
                _shapes.Line(px0, py0, qx, qy, thick, BendColor);
                (px0, py0) = (qx, qy);
            }
            _shapes.Quad(new(x1, y1 - head), new(x1 + head * 0.7f, y1 + 0.5f), new(x1 - head * 0.7f, y1 + 0.5f), new(x1 - head * 0.7f, y1 + 0.5f), BendColor);
            _text.Add(amount, left + icon + gap, y - size * 0.62f, size, BendColor, face: 1);
            y -= row;
        }
        if (note.Has(Technique.Vibrato))
        {
            // A smooth wave, two periods.
            float width = size * 1.5f, amp = size * 0.16f, left = x - width / 2, prevX = left, prevY = y;
            for (var i = 1; i <= 16; i++)
            {
                var t = i / 16f;
                float wx = left + width * t, wy = y - amp * MathF.Sin(t * MathF.PI * 4);
                _shapes.Line(prevX, prevY, wx, wy, thick, MarkColor);
                (prevX, prevY) = (wx, wy);
            }
            y -= row;
        }
        if (note.Has(Technique.Tremolo))
            for (var k = -1; k <= 1; k++)
            {
                var tx = x + k * size * 0.28f;
                _shapes.Line(tx - size * 0.14f, y + size * 0.22f, tx + size * 0.14f, y - size * 0.22f, thick, MarkColor);
            }
    }

    /// <summary>A bend's amount in steps without the arrow ("full", "½"): the highway draws the arrow.</summary>
    internal static string BendAmount(double semitones) => BendLabel(semitones) is { Length: > 1 } label ? label[1..] : "";

    private static string Mark(in Note n) =>
        n.Has(Technique.Mute) ? "X" : n.Has(Technique.PalmMute) ? "PM" : n.Has(Technique.PinchHarmonic) ? "PH" :
        n.Has(Technique.Harmonic) ? "<>" : n.Has(Technique.Tap) ? "T" : n.Has(Technique.HammerOn) ? "h" :
        n.Has(Technique.PullOff) ? "p" : n.Has(Technique.Slap) ? "S" : n.Has(Technique.Pop) ? "P" :
        n.Has(Technique.Accent) ? ">" : n.SlideTo >= 0 || n.UnpitchedSlideTo >= 0 ? (n.SlideTo > n.Fret || n.UnpitchedSlideTo > n.Fret ? "/" : "\\") : "";

    /// <summary>A bend in the guitarist's words: semitones (the model's unit, Rocksmith's and Guitar Pro's) as steps, a full bend being 2.</summary>
    internal static string BendLabel(double semitones) => semitones switch
    {
        <= 0 => "",
        < 0.75 => "↑¼",
        < 1.5 => "↑½",
        < 2.5 => "↑full",
        < 3.5 => "↑1½",
        < 4.5 => "↑2",
        _ => "↑2½",
    };

    // ---------------- 2D ----------------

    private void DrawFretNumbers(ChartData chart, double time)
    {
        var hand = chart.HandAt(time);
        for (var f = 1; f <= NeckFrets(chart); f++)
        {
            if (!Project(new Vector3(FretX(f), 0.01f, NumberZ * _zoom), out var p, out var scale)) continue;
            var inHand = hand is { } h && f >= h.Fret && f < h.Fret + Math.Max(1, h.Width);
            f.TryFormat(_buffer, out var n);
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, Math.Clamp(13 * scale, 9, 26) * _textScale,
                inHand ? new Vector4(1, 1, 1, 1) : new Vector4(0.72f, 0.7f, 0.68f, 1), face: inHand ? 1 : 0);
        }
    }

    private void DrawHud(ChartData chart, double time)
    {
        var s = _textScale;
        var dim = new Vector4(0.7f, 0.7f, 0.78f, 1);
        var section = chart.SectionAt(time);
        if (section >= 0) _text.AddCentered(Settings.Theory != TheoryLabels.Off ? chart.Theory.SectionTitles[section] : chart.Sections[section].Name, _width / 2f, 30 * s, 26 * s, new Vector4(1, 1, 1, 0.95f), face: 1);
        // The scale of the passage being played (or coming within two seconds) under the section.
        var nextY = 58 * s;
        if (Settings.Theory != TheoryLabels.Off && chart.Theory.PhraseAt(time, ahead: 2) is var p and >= 0)
        {
            var phrase = chart.Theory.Phrases[p];
            var size = 20 * s;
            var gap = 8 * s;
            var nameWidth = _text.Font.Width(phrase.Name, size, 1);
            var x = _width / 2f - (nameWidth + gap + _text.Font.Width(phrase.Detail, size * 0.85f)) / 2;
            _text.Add(phrase.Name, x, nextY - size * 0.62f, size, ScaleColor, face: 1);
            _text.Add(phrase.Detail, x + nameWidth + gap, nextY - size * 0.85f * 0.62f, size * 0.85f, dim);
            nextY += 28 * s;
        }
        if (section + 1 < chart.Sections.Length)
        {
            var next = chart.Sections[section + 1];
            var span = _buffer.AsSpan();
            if (span.TryWrite($"next: {next.Name} in {Math.Max(0, next.Start - time):0}s", out var n))
                _text.AddCentered(span[..n], _width / 2f, nextY, 15 * s, dim);
        }
        var length = chart.Song.Length;
        if (ShowSongInfo && _buffer.AsSpan().TryWrite($"{(int)Math.Max(0, time) / 60}:{(int)Math.Max(0, time) % 60:00} / {(int)length / 60}:{(int)length % 60:00}", out var m))
        {
            var w = _text.Font.Width(_buffer.AsSpan(0, m), 16 * s);
            _text.Add(_buffer.AsSpan(0, m), _width - w - 16 * s, 14 * s, 16 * s, dim);
        }
        if (ShowSongInfo) _text.Add(chart.Track.Name, 16 * s, 14 * s, 16 * s, dim, face: 1);
        if (Results is { } results && ReferenceEquals(results.Chart, chart)) DrawScore(chart, results, time);
        var firstNote = chart.Notes.Length > 0 ? chart.Notes[0].Time : 0;
        if (time < firstNote - 0.5 && _buffer.AsSpan().TryWrite($"first note in {firstNote - time:0.0}s", out var k))
            _text.AddCentered(_buffer.AsSpan(0, k), _width / 2f, _height * 0.42f, 22 * s, new Vector4(1, 1, 1, 0.8f));
    }

    /// <summary>Streak and accuracy at the top left; the latest verdict's word above the now line.</summary>
    private void DrawScore(ChartData chart, NoteResults r, double time)
    {
        var s = _textScale;
        if (r.Judged > 0)
        {
            var green = new Vector4(0.55f, 1f, 0.6f, 1);
            if (_buffer.AsSpan().TryWrite($"{r.Streak}", out var n))
                _text.Add(_buffer.AsSpan(0, n), 16 * s, 40 * s, 48 * s, r.Streak > 0 ? green : new Vector4(0.7f, 0.7f, 0.78f, 1), face: 1);
            var w = _text.Font.Width(_buffer.AsSpan(0, n), 48 * s, 1);
            if (_buffer.AsSpan().TryWrite($"streak   {100.0 * r.Hits / r.Judged:0}% of {r.Judged}", out var m))
                _text.Add(_buffer.AsSpan(0, m), 24 * s + w, 62 * s, 20 * s, new Vector4(0.75f, 0.75f, 0.82f, 1));
        }
        var ago = time - r.LastAt;
        if (!(ago is >= 0 and < 0.6)) return;
        var top = StringY(Settings.LowStringOnTop ? 0 : chart.Strings - 1, chart.Strings);
        if (!Project(new Vector3(_camX, top + 0.55f, 0), out var p, out _)) return;
        var alpha = (float)Math.Clamp((0.6 - ago) / 0.25, 0, 1);
        var rise = (float)ago * 40 * s;
        if (!r.LastHit)
            _text.AddCentered("MISS", p.X, p.Y - rise, 30 * s, MissFlash with { W = alpha }, face: 1);
        else if (Math.Abs(r.LastTiming) >= 0.035)
        {
            if (_buffer.AsSpan().TryWrite($"{(r.LastTiming < 0 ? "early" : "late")} {Math.Abs(r.LastTiming) * 1000:0} ms", out var n))
                _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y - rise, 24 * s, new Vector4(1f, 0.85f, 0.35f, alpha), face: 1);
        }
    }

    public void Dispose()
    {
        _opaque.Dispose();
        _translucent.Dispose();
        _text.Dispose();
        _shapes.Dispose();
    }
}
