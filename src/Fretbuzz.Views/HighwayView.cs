using System.Diagnostics;
using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// The 3D note highway (M8): the neck lies on the floor (frets across, time running away from the player), notes
/// fly toward the now line at their string's height and fret. The camera shows the frets played in the next seconds
/// and moves as little as it can (<see cref="HighwayCamera"/>). Draws into a
/// <see cref="RenderTarget"/>; nothing allocates per frame.
/// </summary>
public sealed class HighwayView : IDisposable
{
    private const float FretWidth = 1f, StringGap = 0.2f, BaseY = 0.14f, Length = 42f;
    /// <summary>Where the fret markers lie: on the floor between the strings and the fret numbers.</summary>
    private const float MarkerZ = 0.3f, NumberZ = 0.64f;
    /// <summary>The fretboard in front of the strings, from just behind them to past the fret numbers. The distances in front
    /// of the strings are times the camera's zoom, so the board ends at the picture's edge however wide the picture is.</summary>
    private const float BoardNear = 0.84f, BoardFar = -0.06f;
    private static ReadOnlySpan<int> MarkerFrets => [3, 5, 7, 9, 12, 15, 17, 19, 21, 24];
    private static readonly Vector3 Background = ViewColors.Background;
    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(0.25f, 1f, 0.7f));


    private readonly BoxBatch _opaque, _translucent;
    private readonly TextBatch _text;
    private readonly char[] _buffer = new char[128];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastDraw;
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
    /// <summary>Detection results to show (hit flashes, missed notes greyed); null shows the chart only.</summary>
    public NoteResults? Results { get; set; }

    private static readonly Vector4 HitColor = new(0.45f, 1f, 0.55f, 1), MissColor = new(0.55f, 0.16f, 0.15f, 1), MissFlash = new(1f, 0.15f, 0.1f, 1);
    /// <summary>How long a hit or miss effect lasts, from its verdict.</summary>
    private const double Effect = 0.45;
    /// <summary>How long a pending gem waits at the now line for its verdict.</summary>
    private const double Wait = 0.35;

    public HighwayView(Renderer renderer, Font font)
    {
        _opaque = new BoxBatch(renderer);
        _translucent = new BoxBatch(renderer, 8192);
        _text = new TextBatch(renderer, font);
    }

    private float Mirror => Settings.LeftHanded ? -1f : 1f;
    private float FretX(float fret) => Mirror * (fret - 0.5f) * FretWidth;   // the middle of a fret's space
    private float FretLineX(int fret) => Mirror * fret * FretWidth;          // the fret wire (0 = nut)
    private float Speed => Math.Max(2f, Settings.NoteSpeed);
    private float Z(double noteTime, double now) => -(float)(noteTime - now) * Speed;
    private double Ahead => Length / Speed;

    private float StringY(int s, int strings) => BaseY + (Settings.LowStringOnTop ? strings - 1 - s : s) * StringGap;
    private Vector4 StringColor(int s, int strings) => Palette.Color(s, strings);

    /// <summary>Draws <paramref name="chart"/> at chart time <paramref name="time"/> into <paramref name="target"/>.</summary>
    public void Draw(RenderTarget target, int width, int height, ChartData chart, double time)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = (float)Math.Clamp(now - _lastDraw, 0, 0.1);
        _lastDraw = now;
        _width = width;
        _height = height;
        _textScale = height / 720f;
        target.Begin(width, height, Background);

        UpdateCamera(chart, time, dt, (float)width / Math.Max(1, height));
        _opaque.Clear();
        _translucent.Clear();
        DrawNeck(chart, time);
        DrawHandPositions(chart, time);
        DrawBeats(chart, time);
        DrawChords(chart, time);
        DrawNotes(chart, time);
        _opaque.Draw(_viewProj, Light, Length * 0.55f, Length, Background);
        _translucent.Draw(_viewProj, Light, Length * 0.55f, Length, Background, translucent: true);
        DrawFretNumbers(chart, time);
        DrawHud(chart, time);
        _text.Flush(width, height);
        target.End();
    }

    // ---------------- camera ----------------

    private void UpdateCamera(ChartData chart, double time, float dt, float aspect)
    {
        // Which frets are in the picture is the camera's business: it keeps still while it can (HighwayCamera).
        _camera.Update(chart, time, dt);
        _camX = FretLineX(0) + Mirror * _camera.Center * FretWidth;
        _camWidth = _camera.Width;
        // Some neck on both sides of what is played; a wider stretch pulls back only a little, so the zoom stays calm too.
        var zoom = _zoom = 0.9f + _camWidth * 0.05f;
        var eye = new Vector3(_camX, 4.5f * zoom, 6.2f * zoom);
        // Looking far down the neck puts the strings near the bottom of the picture: none of it is left empty.
        var view = Matrix4x4.CreateLookAt(eye, new Vector3(_camX, 0.3f, -7.2f * zoom), Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI * 46 / 180, aspect, 0.1f, 120f);
        _viewProj = view * proj;
    }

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
        var frets = chart.MaxFret + 1;
        var mid = -Length / 2 + 0.5f;
        var half = Length / 2 + 0.5f;
        var neckCenter = (FretLineX(0) + FretLineX(frets)) / 2;
        var neckHalf = frets * FretWidth / 2 + 0.25f;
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
            _opaque.Add(new Vector3(FretX(f), -0.028f, mid), new Vector3(FretWidth / 2 - 0.02f, 0.004f, half), new Vector4(0.11f, 0.11f, 0.145f, 1));
        }
        // Where the hand is looked for, the neck itself: a fretboard in front of the strings with its fret wires and
        // inlays (two on the octaves), and every wire standing up behind the strings as a fret bar.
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
        foreach (var f in MarkerFrets)
        {
            if (f > frets) break;
            var x = FretX(f);
            var size = new Vector3(0.12f, 0.004f, 0.12f);
            if (f % 12 == 0)
            {
                _opaque.Add(new Vector3(x - 0.22f, 0.002f, markerZ), size, inlay);
                _opaque.Add(new Vector3(x + 0.22f, 0.002f, markerZ), size, inlay);
            }
            else _opaque.Add(new Vector3(x, 0.002f, markerZ), size, inlay);
        }
        // The strings at the now line.
        for (var s = 0; s < chart.Strings; s++)
        {
            var thick = 0.010f + 0.010f * (chart.Strings - 1 - s) / Math.Max(1, chart.Strings - 1) * (chart.Strings > 1 ? 1 : 0) + 0.004f;
            _opaque.Add(new Vector3(neckCenter, StringY(s, chart.Strings), 0), new Vector3(neckHalf, thick, thick), StringColor(s, chart.Strings), glow: 0.35f);
        }
    }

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

    private void DrawBeats(ChartData chart, double time)
    {
        var frets = chart.MaxFret + 1;
        var neckCenter = (FretLineX(0) + FretLineX(frets)) / 2;
        var neckHalf = frets * FretWidth / 2 + 0.25f;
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
            if (!chart.ChordRepeats[c] && chord.Time > time && chart.ShapeName(c) is { Length: > 0 } name
                && Project(center with { Y = center.Y + half.Y + 0.25f }, out var p, out var scale))
                _text.AddCentered(name, p.X, p.Y, Math.Clamp(26 * scale, 10, 40) * _textScale, new Vector4(1, 1, 1, 1), face: 1);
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
                halfX = FretWidth * 0.4f;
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
                ExpectedNote(note, results!, x, y, halfX, color, time);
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
            _opaque.Add(new Vector3(x, y, 0), new Vector3(halfX + FretWidth * 0.1f, 0.03f, 0.03f), Vector4.Lerp(HitColor, color, k), glow: 1 - k);
        }
        else
        {
            _translucent.Add(new Vector3(x, y, 0), new Vector3(halfX * (1.05f + 0.3f * k), 0.12f + 0.1f * k, 0.12f), MissFlash with { W = 0.9f * fade }, glow: 1);
            _opaque.Add(new Vector3(x, y, 0), new Vector3(halfX + FretWidth * 0.1f, 0.03f, 0.03f), MissFlash, glow: 1 - k);
            _opaque.Add(new Vector3(x, y - 0.4f * k * k, (float)age * Speed), new Vector3(halfX * 0.9f, 0.07f, 0.12f), MissColor);
        }
    }

    /// <summary>
    /// The note to play while the song waits for it: on the line once the song reaches it, bigger, pulsing while the
    /// song stands still, its fret number and techniques above it; a wrong attack makes it flare (instead of a "miss").
    /// </summary>
    private void ExpectedNote(in Note note, NoteResults r, float x, float y, float halfX, Vector4 color, double time)
    {
        var z = Z(Math.Max(note.Time, time), time);
        var atLine = note.Time <= time + 0.02;
        // The song's time stands still while it waits: the pulse runs on the wall clock.
        var pulse = r.Waiting ? 0.5f + 0.5f * MathF.Sin((float)(Stopwatch.GetTimestamp() % Stopwatch.Frequency / (double)Stopwatch.Frequency * Math.PI * 2)) : 0;
        var wrong = NoteResults.WallNow - r.WrongAt is var ago and >= 0 and < 0.5 ? (float)(1 - ago / 0.5) : 0;
        var grow = atLine ? 1.15f + 0.1f * pulse + 0.25f * wrong : 1;
        var halfY = note.Has(Technique.Harmonic) || note.Has(Technique.PinchHarmonic) ? 0.13f : 0.085f;
        if (note.Fret == 0) halfY *= 0.6f;
        _opaque.Add(new Vector3(x, y, z), new Vector3(halfX * grow, halfY * grow, 0.14f), Vector4.Lerp(color, new Vector4(1, 1, 1, 1), 0.25f * pulse), glow: atLine ? 0.6f + 0.4f * pulse : 0.3f);
        if (atLine)
        {
            // A ring of light around it, and the fret under it lit, so the eye finds where to play.
            _translucent.Add(new Vector3(x, y, 0), new Vector3(halfX * (1.35f + 0.15f * pulse), halfY * 2.2f, 0.16f), Vector4.Lerp(color, new Vector4(1, 1, 1, 1), 0.4f) with { W = 0.35f + 0.25f * pulse }, glow: 1);
            if (wrong > 0) _translucent.Add(new Vector3(x, y, 0), new Vector3(halfX * (1.5f + 0.5f * (1 - wrong)), halfY * 3f, 0.2f), new Vector4(1f, 0.8f, 0.3f, 0.7f * wrong), glow: 1);
            _translucent.Add(new Vector3(x, -0.005f, 0), new Vector3(halfX * 1.2f, 0.006f, 0.5f), color with { W = 0.5f + 0.3f * pulse }, glow: 1);
        }
        if (!Project(new Vector3(x, y + 0.24f, z), out var p, out var scale)) return;
        var px = Math.Clamp(26 * scale, 14, 40) * _textScale * (atLine ? 1.2f : 1);
        var white = new Vector4(1, 1, 1, 1);
        if (note.Fret > 0 || atLine)
        {
            note.Fret.TryFormat(_buffer, out var n);
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, px, white, face: 1);
        }
        var mark = Mark(note);
        var bend = BendLabel(note.MaxBend);
        var y2 = p.Y - px * 1.05f;
        if (mark.Length > 0) { _text.AddCentered(mark, p.X, y2, px * 0.85f, new Vector4(1f, 0.85f, 0.35f, 1), face: 1); y2 -= px * 0.95f; }
        if (bend.Length > 0) _text.AddCentered(bend, p.X, y2, px * 0.85f, new Vector4(0.6f, 0.9f, 1f, 1), face: 1);
    }

    private void DrawTail(in Note note, float x, float y, Vector4 color, double time)
    {
        var from = Math.Max(note.Time, time);
        var to = Math.Min(note.Time + note.Sustain, time + Ahead);
        if (to <= from) return;
        var tailColor = color * new Vector4(0.75f, 0.75f, 0.75f, 1);
        var slideTo = note.SlideTo >= 0 ? note.SlideTo : note.UnpitchedSlideTo;
        var wavy = note.MaxBend > 0 || note.Has(Technique.Vibrato) || note.Has(Technique.Tremolo);
        if (!wavy)
        {
            var z0 = Z(from, time);
            var z1 = Z(to, time);
            var skew = 0f;
            var cx = x;
            if (slideTo > 0)
            {
                // x moves linearly from the fret to the slide target over the sustain.
                var x1 = FretX(slideTo);
                var mid = (from + to) / 2;
                cx = x + (x1 - x) * (float)((mid - note.Time) / note.Sustain);
                skew = (x1 - x) / (-(float)note.Sustain * Speed);
            }
            _opaque.Add(new Vector3(cx, y, (z0 + z1) / 2), new Vector3(0.07f, 0.03f, (z0 - z1) / 2), tailColor, skew);
            return;
        }
        // Bends lift the tail by the bent amount, vibrato wiggles it, tremolo breaks it into dashes.
        const double Step = 0.035;
        var k = 0;
        for (var t = from; t < to; t += Step, k++)
        {
            var t1 = Math.Min(to, t + Step);
            if (note.Has(Technique.Tremolo) && k % 2 == 1) continue;
            var tm = (t + t1) / 2;
            var lift = (float)BendAt(note, tm) * 0.16f;
            var wiggle = note.Has(Technique.Vibrato) ? MathF.Sin((float)(tm * Math.PI * 2 * 5.5)) * 0.09f : 0;
            var cx = x;
            if (slideTo > 0) cx = x + (FretX(slideTo) - x) * (float)((tm - note.Time) / note.Sustain);
            var z0 = Z(t, time);
            var z1 = Z(t1, time);
            _opaque.Add(new Vector3(cx + wiggle, y + lift, (z0 + z1) / 2), new Vector3(0.07f, 0.03f, (z0 - z1) / 2 + 0.005f), tailColor);
        }
    }

    private static double BendAt(in Note note, double time)
    {
        if (note.Bend is not { Length: > 0 } bend) return note.MaxBend > 0 && time > note.Time ? note.MaxBend : 0;
        if (time <= bend[0].Time) return bend[0].Time <= note.Time ? bend[0].Semitones : 0;
        for (var i = 1; i < bend.Length; i++)
            if (time <= bend[i].Time)
            {
                var a = bend[i - 1];
                var b = bend[i];
                return a.Semitones + (b.Semitones - a.Semitones) * (time - a.Time) / Math.Max(1e-6, b.Time - a.Time);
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
        var mark = Mark(note);
        var bend = BendLabel(note.MaxBend);
        if (mark.Length == 0 && bend.Length == 0) return;
        var y2 = p.Y - px * 1.05f;
        var yellow = new Vector4(1f, 0.85f, 0.35f, 1);
        if (mark.Length > 0) { _text.AddCentered(mark, p.X, y2, px * 0.85f, yellow, face: 1); y2 -= px * 0.95f; }
        if (bend.Length > 0) _text.AddCentered(bend, p.X, y2, px * 0.85f, new Vector4(0.6f, 0.9f, 1f, 1), face: 1);
    }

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
        for (var f = 1; f <= chart.MaxFret; f++)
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
        if (section >= 0) _text.AddCentered(chart.Sections[section].Name, _width / 2f, 30 * s, 26 * s, new Vector4(1, 1, 1, 0.95f), face: 1);
        if (section + 1 < chart.Sections.Length)
        {
            var next = chart.Sections[section + 1];
            var span = _buffer.AsSpan();
            if (span.TryWrite($"next: {next.Name} in {Math.Max(0, next.Start - time):0}s", out var n))
                _text.AddCentered(span[..n], _width / 2f, 58 * s, 15 * s, dim);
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
    }
}
