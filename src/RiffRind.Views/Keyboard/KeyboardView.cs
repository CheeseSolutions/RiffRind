using System.Diagnostics;
using System.Numerics;
using RiffRind.Charts;
using RiffRind.Charts.Keyboard;
using RiffRind.Music;
using RiffRind.Music.Keyboard;
using RiffRind.Play;
using RiffRind.Play.Keyboard;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Views.Keyboard;

/// <summary>
/// A part on a keyboard: the keys lie across the now line with their near ends toward the player, and every note
/// comes down its key's lane as a bar as long as it is held, reaching the key when it is to be struck (the guitar
/// highway's picture, with keys for strings and frets). Keys the player holds go down and light up; verdicts flash
/// where the note met its key; the note the song waits for has its lane lit. It draws any chart by its pitches
/// (<see cref="Chart.Sounds"/>): a keyboard's part with its hands' colours, a guitar's part as the keys that sound it.
/// Nothing allocates per frame.
/// </summary>
public sealed partial class KeyboardView : IChartView
{
    /// <summary>How far the lanes reach (world units) from the usual distance, as the highway's; from further away
    /// (<see cref="UsualZoom"/> and up: a long keyboard) they reach as much further, and the notes travel as much faster.</summary>
    private const float UsualLength = 42f, UsualZoom = 1.3f;
    private float Length => UsualLength * _far;
    private float _far = 1;
    /// <summary>A white key's width at most (world units), the widest a keyboard is drawn, and room beside it.</summary>
    private const float MaxKey = 0.42f, Margin = 0.3f;
    private const float MinZoom = 0.6f, MaxZoom = 3.2f;
    /// <summary>A white key's length (as much of it as is drawn) and height and a black key's, in white key widths;
    /// how far a held key goes down. A real keyboard's proportions (<see cref="KeyLayout"/>): the hands are a real hand's.</summary>
    private const float WhiteLength = 4.0f, WhiteHeight = 0.6f, BlackLength = WhiteLength - (float)(KeyLayout.WhiteFrontMm / KeyLayout.WhiteMm),
        BlackRise = (float)(KeyLayout.BlackRiseMm / KeyLayout.WhiteMm), Travel = (float)(KeyLayout.TravelMm / KeyLayout.WhiteMm);
    /// <summary>How much further down the camera looks with the hands shown (in white key widths): the wrists are in the picture.</summary>
    private const float HandRoom = 2.2f;
    /// <summary>A bar's height, and the least length a short note is drawn with (world units).</summary>
    private const float BarHeight = 0.045f, MinBar = 0.16f;
    /// <summary>How far a black key's front leans back over its height (depth per unit of height).</summary>
    private const float BlackSlope = 0.35f;
    private float Bar => BarHeight * _far;
    /// <summary>How far the camera looks down past the now line, per unit of key length: the keys' near ends stay in the picture.</summary>
    private const float LookDown = 1.05f;
    /// <summary>The colours it draws in: the stage (<see cref="ViewPalette"/>; brighter in High contrast).</summary>
    public ViewPalette Colors { get; set; } = ViewPalette.Stage;
    private Vector4 Floor => Colors.KeyLane;
    private Vector4 BlackLane => Colors.BlackKeyLane;
    private Vector4 OctaveLine => Colors.OctaveLine;

    private readonly BoxBatch _opaque, _translucent;
    /// <summary>Light: what glows around a thing and what falls from it on others (added to the picture, <see cref="BoxPass.Light"/>).</summary>
    private readonly BoxBatch _light;
    private readonly Backdrop _backdrop;
    private readonly TextBatch _text;
    private readonly ChartHud _hud;
    private readonly char[] _buffer = new char[32];
    private LaneCamera _lane;
    /// <summary>The camera, the light and the fog this frame (<see cref="LaneScene"/>).</summary>
    private Scene _scene;
    private int _width, _height;
    private float _textScale;

    // The chart as this view needs it, worked out when the chart (or what else is shown) changes.
    private Chart? _chart;
    private (int Lowest, int Highest)? _include;
    private KeyLayout _keys = new(48, 72);
    private byte[] _hand = [], _velocity = [];
    private string[] _octaves = [];
    private float _unit = MaxKey, _left;

    // This frame: which keys the chart sounds now (and for which hand), which it waits for.
    private readonly float[] _sounding = new float[KeyState.Keys], _expected = new float[KeyState.Keys], _wrong = new float[KeyState.Keys];
    private readonly byte[] _soundingHand = new byte[KeyState.Keys];

    public KeyboardViewOptions Options { get; set; } = new();
    /// <summary>Detection results to show (hit flashes, missed notes greyed); null shows the chart only.</summary>
    public NoteResults? Results { get; set; }

    public KeyboardView(Renderer renderer, Font font)
    {
        _opaque = new BoxBatch(renderer, 8192);
        _translucent = new BoxBatch(renderer, 8192);
        _light = new BoxBatch(renderer, 2048);
        _backdrop = new Backdrop(renderer);
        _text = new TextBatch(renderer, font);
        _hud = new ChartHud(_text);
        _bodies = [new BodyBatch(renderer), new BodyBatch(renderer)];
        foreach (var state in _hand2) state.Forget();
    }

    private float Speed => Math.Max(2f, Options.NoteSpeed) * _far;
    private float Z(double noteTime, double now) => -(float)(noteTime - now) * Speed;
    private double Ahead => Length / Speed;
    /// <summary>The middle of a key (and of its lane) across the picture.</summary>
    private float X(int pitch) => _left + (float)_keys.Center(pitch) * _unit;
    private float HalfWidth(int pitch) => (float)KeyLayout.WidthOf(pitch) * _unit / 2;

    public void Draw(RenderTarget target, int width, int height, Chart chart, double time)
    {
        _width = width;
        _height = height;
        _textScale = height / 720f;
        target.Begin(width, height, Colors.Background);
        _hud.Colors = Colors;
        Prepare(chart);
        Frame((float)width / Math.Max(1, height));
        _scene = LaneScene.Of(_lane, Colors, Length, width, height);
        _backdrop.Draw(_scene);

        _opaque.Clear();
        _translucent.Clear();
        _light.Clear();
        Array.Clear(_sounding);
        Array.Clear(_expected);
        Array.Clear(_wrong);
        DrawLanes();
        DrawBeats(chart, time);
        LayoutHands(chart, time);
        DrawNotes(chart, time);
        DrawKeys();
        _opaque.Draw(_scene);
        _translucent.Draw(_scene, BoxPass.Translucent);
        _light.Draw(_scene, BoxPass.Light);
        DrawHandBodies(height);
        DrawKeyNames();
        DrawFingertipNumbers();
        DrawHud(chart, time);
        _text.Flush(width, height);
        target.End();
    }

    /// <summary>
    /// Puts the camera as close as shows every key down to its near end (which is nearer the camera than the now line,
    /// and so wider in the picture). A long keyboard gets narrower keys rather than a camera far away.
    /// </summary>
    private void Frame(float aspect)
    {
        var whites = (float)_keys.Width;
        _unit = MaxKey;
        for (var pass = 0; pass < 2; pass++)
        {
            var half = whites * _unit / 2;
            var zoom = LaneCamera.ZoomFor(half + Margin, aspect, 0);
            for (var i = 0; i < 6; i++)
            {
                zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
                _lane.Look(0, zoom, aspect, LookDown * (WhiteLength + (Options.Hands ? HandRoom : 0)) * _unit);
                // Where the keyboard's near corner lands, in half pictures from the middle: 1 is the picture's edge.
                var corner = Vector4.Transform(new Vector4(half + Margin * 0.5f, 0, WhiteLength * _unit, 1), _lane.ViewProj);
                var at = corner.W > 0.05f ? corner.X / corner.W : 2;
                _far = Math.Max(1, zoom / UsualZoom);
                if (at <= 1 || zoom >= MaxZoom) break;
                zoom *= at;
            }
            // Still off the picture from as far as the camera goes: narrower keys.
            var edge = Vector4.Transform(new Vector4(half + Margin * 0.5f, 0, WhiteLength * _unit, 1), _lane.ViewProj);
            var over = edge.W > 0.05f ? edge.X / edge.W : 2;
            if (over <= 1.001f) break;
            _unit /= over;
        }
        _left = -whites * _unit / 2;
    }

    void IChartView.Draw(RenderTarget target, int width, int height, Chart chart, double time) => Draw(target, width, height, chart, time);

    /// <summary>Which keys to show, and each note's hand and force: once per chart.</summary>
    private void Prepare(Chart chart)
    {
        var planned = Options.Hands || Options.FingerNumbers;
        if (ReferenceEquals(chart, _chart) && _include == Options.Include && planned == (_hands is not null)) return;
        (_chart, _include) = (chart, Options.Include);
        _hands = planned ? KeyHands.Of(chart) : null;
        foreach (var state in _hand2) state.Forget();
        var sounds = chart.Sounds;
        _hand = new byte[sounds.Length];
        _velocity = new byte[sounds.Length];
        Array.Fill(_velocity, (byte)KeyboardNote.Usual);
        if (chart.Part is KeyboardPart keyboard)
        {
            var notes = keyboard.Sorted(); // the chart's sounds follow this order
            for (var i = 0; i < notes.Length && i < sounds.Length; i++)
                (_hand[i], _velocity[i]) = ((byte)notes[i].Hand, (byte)Math.Clamp(notes[i].Velocity, 1, NoteEvent.Full));
        }
        // (With a plan, every note has a hand: the part's own where it writes one.)
        if (_hands is { } hands)
            for (var i = 0; i < sounds.Length; i++) _hand[i] = (byte)hands.Fingering.Hands[i];
        var (low, high) = (int.MaxValue, int.MinValue);
        foreach (var sound in sounds)
            if (PitchOf(sound) is { } pitch) (low, high) = (Math.Min(low, pitch), Math.Max(high, pitch));
        if (Options.Include is var (from, to)) (low, high) = (Math.Min(low, from), Math.Max(high, to));
        if (low > high) (low, high) = (48, 72);
        _keys = KeyLayout.Octaves(Math.Clamp(low, 0, KeyState.Keys - 1), Math.Clamp(high, 0, KeyState.Keys - 1) - 1);
        // (Octaves ends on the C above: a part that ends on a B doesn't need that C's octave.)
        if (_keys.Highest < high) _keys = new KeyLayout(_keys.Lowest, Math.Min(KeyState.Keys - 1, _keys.Highest + 12));
        _alongZero = (float)(KeyLayout.Along(_keys.Lowest) - _keys.Center(_keys.Lowest));
        _octaves = new string[KeyState.Keys];
        for (var pitch = 0; pitch < _octaves.Length; pitch++) _octaves[pitch] = pitch % 12 == 0 ? Notes.Name(pitch) : "";
    }

    /// <summary>The key a note is struck on; null: none (a dead note, a pitch off the keyboard).</summary>
    private static int? PitchOf(in PartNote sound) =>
        sound.Is(NoteTraits.Ignored) ? null : (sound.Attack ?? sound.Pitch) is >= 0 and < KeyState.Keys and var pitch ? pitch : null;

    // ---------------- lanes and beats ----------------

    private void DrawLanes()
    {
        var half = (float)_keys.Width * _unit / 2;
        _opaque.Add(new Vector3(0, -0.03f, -Length / 2), new Vector3(half, 0.01f, Length / 2), Floor);
        for (var pitch = _keys.Lowest; pitch <= _keys.Highest; pitch++)
        {
            // The black keys' lanes are darker, and a line runs between B and C: where a note is going shows from afar.
            if (KeyLayout.IsBlack(pitch))
                _opaque.Add(new Vector3(X(pitch), -0.0185f, -Length / 2), new Vector3(HalfWidth(pitch), 0.002f, Length / 2), BlackLane);
            else if (pitch % 12 == 0 && pitch > _keys.Lowest)
                _opaque.Add(new Vector3(X(pitch) - HalfWidth(pitch), -0.017f, -Length / 2), new Vector3(0.008f, 0.002f, Length / 2), OctaveLine);
            // A hairline between two white keys' lanes (B|C has the octave's line, a black key's lane lies over the others).
            else if (!KeyLayout.IsBlack(pitch) && pitch > _keys.Lowest && !KeyLayout.IsBlack(pitch - 1))
                _opaque.Add(new Vector3(X(pitch) - HalfWidth(pitch), -0.0185f, -Length / 2), new Vector3(0.004f, 0.002f, Length / 2), Colors.KeyLaneLine);
            // Every other octave a shade lighter: which octave a far note is in shows without counting.
            if (pitch % 12 == 0 && pitch / 12 % 2 == 0 && pitch + 11 <= _keys.Highest + 1)
            {
                float from = X(pitch) - HalfWidth(pitch), to = X(Math.Min(pitch + 11, _keys.Highest)) + HalfWidth(Math.Min(pitch + 11, _keys.Highest));
                _opaque.Add(new Vector3((from + to) / 2, -0.0198f, -Length / 2), new Vector3((to - from) / 2, 0.001f, Length / 2), Colors.KeyLaneOctave);
            }
        }
        // (A rail along each edge, as the highway has.)
        foreach (var side in (ReadOnlySpan<float>)[-1, 1])
            _opaque.Add(new Vector3(side * half, -0.012f, -Length / 2), new Vector3(0.012f, 0.008f, Length / 2), Colors.LaneRail, shape: BoxShape.RodZ, surface: Surfaces.Steel);
    }

    private void DrawBeats(Chart chart, double time)
    {
        var half = (float)_keys.Width * _unit / 2;
        for (var i = chart.FirstBeat(time); i < chart.Beats.Length; i++)
        {
            var b = chart.Beats[i];
            if (b.Time > time + Ahead) break;
            if (b.Time < time) continue;
            var z = Z(b.Time, time);
            var down = b.IsDownbeat;
            LaneScene.Beat(_opaque, Colors, 0, half, -0.014f, z, down);
            if (down && _lane.Project(new Vector3(-half - 0.3f, 0, z), _width, _height, out var p, out var scale))
            {
                b.Measure.TryFormat(_buffer, out var n);
                _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, Math.Clamp(16 * scale, 8, 22) * _textScale, Colors.BarNumber);
            }
        }
    }

    // ---------------- notes ----------------

    private void DrawNotes(Chart chart, double time)
    {
        var sounds = chart.Sounds;
        var hidden = Options.HideNotes;
        for (var i = chart.FirstNote(time); i < sounds.Length; i++)
        {
            ref readonly var note = ref sounds[i];
            if (note.Time > time + Ahead) break;
            if (PitchOf(note) is not { } pitch || !_keys.Has(pitch)) continue;
            var end = note.End;
            var look = NoteLook.Of(Results, chart, i, time);
            var age = time - note.Time;
            // How long a struck note stays at the line (as on the highway): the note to play until it is played.
            var keep = look.State switch
            {
                null => NoteLook.Linger,
                NoteState.Pending => look.Expected ? double.MaxValue : look.Following ? NoteLook.Linger : NoteLook.Wait,
                _ => look.JudgedAge < NoteLook.Effect ? double.MaxValue : 0,
            };
            if (age > keep && end < time) continue;

            var (x, half) = (X(pitch), HalfWidth(pitch) * 0.86f);
            var black = KeyLayout.IsBlack(pitch);
            var y = (black ? BlackRise * _unit : 0) + Bar;
            var color = Colors.Ink(Options.NoteColor(_hand[i]));
            // A soft note is paler, a hard one full.
            color = Vector4.Lerp(color * new Vector4(0.62f, 0.62f, 0.62f, 1), color, _velocity[i] / (float)NoteEvent.Full);
            var held = Results is { } r && look.State is not null ? r.Technique[i] : NoteState.Pending;
            if (look.State == NoteState.Miss || held == NoteState.Miss) color = Colors.Missed;
            else if (look.State == NoteState.Hit && age >= 0) color = Vector4.Lerp(color, Colors.Hit, 0.55f);

            if (age >= 0 && end > time && look.State != NoteState.Miss && !look.Expected)
            {
                // It sounds now: its key is the one to hold.
                _sounding[pitch] = 1;
                _soundingHand[pitch] = _hand[i];
            }
            if (look.Expected)
            {
                _expected[pitch] = look.Waiting ? 2 : 1;
                _soundingHand[pitch] = _hand[i];
                _wrong[pitch] = Math.Max(_wrong[pitch], look.Wrong);
            }
            if (look.Judged && look.JudgedAge is >= 0 and < NoteLook.Effect) JudgedEffect(look.State == NoteState.Hit, x, y, half, Colors.Ink(Options.NoteColor(_hand[i])), (float)(look.JudgedAge / NoteLook.Effect));
            if (hidden) continue;

            // The bar from its attack to its end, cut off at the line once it is struck (the note to play waits there whole).
            var near = look.Expected ? Z(Math.Max(note.Time, time), time) : Math.Min(0, Z(note.Time, time));
            var far = look.Expected ? near - Math.Max(MinBar, (float)note.Length * Speed) : Math.Min(near - (age < 0 ? MinBar : 0), Z(end, time));
            if (far < -Length) far = -Length;
            if (near - far < 0.004f) continue;
            // A bar is a rounded bead of its hand's colour, with its shadow under it on the lane.
            var bead = Surfaces.Note(MathF.Min(half * 0.45f, Bar));
            _opaque.Add(new Vector3(x, y, (near + far) / 2), new Vector3(half, Bar, (near - far) / 2), color, glow: look.Expected ? 0.15f : age >= 0 ? 0.15f : 0, shape: BoxShape.Rounded, surface: bead);
            _translucent.Add(new Vector3(x, y - Bar - 0.002f, (near + far) / 2), new Vector3(half * 1.3f, 0.001f, (near - far) / 2 + 0.05f * _far), Colors.Shadow, shape: BoxShape.FloorSoft,
                surface: Surfaces.Soft(feather: 0.6f));
            // A bright cap where it is struck: the attack reads apart from the bar's length.
            if (age < 0 || look.Expected)
            {
                _opaque.Add(new Vector3(x, y + 0.006f, near - 0.035f * _far), new Vector3(half + 0.006f, Bar + 0.006f, 0.035f * _far), Vector4.Lerp(color, Vector4.One, 0.45f), glow: 0.3f,
                    shape: BoxShape.Rounded, surface: bead);
            }
            // While it sounds its light falls on the lane before the line.
            if (Options.Glow && age >= 0 && end > time && look.State != NoteState.Miss)
                JudgedLook.Pool(_light, new Vector3(x, y - Bar + 0.001f, -0.45f * _far), half * 2.2f, 0.5f * _far, color with { W = 0.3f });
            // Its finger, where it is struck: readable before it arrives.
            if (Options.FingerNumbers && _hands is { } plan && plan.Fingering.Fingers[i] is > 0 and var finger && (age < 0 || look.Expected) && note.TiedFrom < 0
                && _lane.Project(new Vector3(x, y + Bar + 0.01f, near - 0.16f * _far), _width, _height, out var at, out var size))
            {
                _text.AddCentered(FingerDigits[finger], at.X, at.Y, Math.Clamp(_unit * 40 * size, 8, 24) * _textScale, Colors.FingerDigit, face: 1);
            }
        }
    }

    /// <summary>
    /// The verdict's effect where the note met its key (<paramref name="k"/>: 0 → 1 over <see cref="NoteLook.Effect"/>):
    /// a hit grows a green burst out of the line, a miss flashes red.
    /// </summary>
    private void JudgedEffect(bool hit, float x, float y, float half, Vector4 color, float k)
    {
        // (Over the keys' far ends, lying flat: JudgedLook.)
        var at = new Vector3(x, y + Bar + 0.004f, -0.02f);
        if (hit) JudgedLook.Hit(_light, at, half, color, k, standing: false);
        else JudgedLook.Miss(_light, at, half, k, standing: false);
    }

    // ---------------- the keyboard ----------------

    private void DrawKeys()
    {
        var pressed = Options.Pressed;
        var gap = Math.Min(0.012f, _unit * 0.04f);
        // The song's time stands still while it waits: the pulse runs on a steady clock.
        var phase = NoteLook.RingPhase;
        var pulse = 0.5f + 0.5f * MathF.Cos(phase * MathF.Tau);
        for (var pitch = _keys.Lowest; pitch <= _keys.Highest; pitch++)
        {
            var black = KeyLayout.IsBlack(pitch);
            var (x, half) = (X(pitch), HalfWidth(pitch) - gap);
            var length = (black ? BlackLength : WhiteLength) * _unit;
            var height = WhiteHeight * _unit;
            var top = black ? BlackRise * _unit : 0;
            var color = black ? Options.Black : Options.White;
            var glow = 0f;
            var down = pressed?.Velocity(pitch) ?? 0;
            if (_sounding[pitch] > 0)
            {
                // The key a sounding note wants held: tinted with the note's colour.
                color = Vector4.Lerp(color, Colors.Ink(Options.NoteColor(_soundingHand[pitch])), 0.55f);
                glow = 0.15f;
            }
            if (_expected[pitch] > 0)
            {
                // The key the song waits for: lit in the note's colour, pulsing while the song stands still.
                var lit = _expected[pitch] > 1 ? 0.55f + 0.35f * pulse : 0.6f;
                color = Vector4.Lerp(color, Colors.Ink(Options.NoteColor(_soundingHand[pitch])), lit);
                glow = 0.3f;
                _translucent.Add(new Vector3(x, top + 0.004f, -Length / 4), new Vector3(half, 0.003f, Length / 4), Colors.Ink(Options.NoteColor(_soundingHand[pitch])) with { W = 0.16f }, glow: 0.3f);
            }
            // Under a ghost finger it goes down with the finger (the player's own key, below, is the player's).
            if (down <= 0 && _ghostDown[pitch] > 0) top -= Travel * _unit * _ghostDown[pitch];
            if (down > 0)
            {
                // Held by the player: down, and lit the more the harder it was struck.
                top -= Travel * _unit;
                color = Vector4.Lerp(color, Options.Held, 0.45f + 0.4f * down / NoteEvent.Full);
                glow = Math.Max(glow, 0.25f);
            }
            if (_wrong[pitch] > 0) color = Vector4.Lerp(color, Colors.Wrong, _wrong[pitch]);
            // A white key is polished and rounded at its edges; a black one lacquered, its front sloping back.
            var round = MathF.Min(0.02f, _unit * 0.07f);
            if (black)
            {
                _opaque.Add(new Vector3(x, top - height / 2, length / 2 + 0.01f), new Vector3(half, height / 2, length / 2), color with { W = 1 }, glow: glow, slopeZ: -BlackSlope,
                    shape: BoxShape.Rounded, surface: Surfaces.Lacquer(round));
            }
            else
            {
                _opaque.Add(new Vector3(x, top - height / 2, length / 2 + 0.01f), new Vector3(half, height / 2, length / 2), color with { W = 1 }, glow: glow, shape: BoxShape.Rounded, surface: Surfaces.Ivory(round));
            }
            // A black key's shadow on the white keys beside it (the light comes from the right and behind the player).
            if (black)
            {
                _translucent.Add(new Vector3(x - half * 0.35f, 0.0015f, length / 2 + 0.03f), new Vector3(half * 1.7f, 0.001f, length / 2 + 0.04f), Colors.Shadow, shape: BoxShape.FloorSoft,
                    surface: Surfaces.Soft(feather: 0.7f, round: 0.3f));
            }
            // The light of a sounding or waited-for note on its key.
            if (Options.Glow && (_sounding[pitch] > 0 || _expected[pitch] > 0))
                JudgedLook.Pool(_light, new Vector3(x, top + 0.002f, length * 0.4f), half * 1.5f, length * 0.5f, Colors.Ink(Options.NoteColor(_soundingHand[pitch])) with { W = 0.16f });
        }
        // The edge the notes arrive at: a bright rail, the felt behind it; and the keyboard's case under the keys and at their two ends.
        var halfBoard = (float)_keys.Width * _unit / 2;
        float keysLength = WhiteLength * _unit, keysHeight = (WhiteHeight + Travel) * _unit;
        _opaque.Add(new Vector3(0, 0.012f, -0.012f), new Vector3(halfBoard, 0.012f, 0.012f), Colors.HitLine, glow: 0.35f, shape: BoxShape.RodX, surface: Surfaces.Steel);
        _opaque.Add(new Vector3(0, -0.004f, -0.07f), new Vector3(halfBoard, 0.006f, 0.045f), Colors.Felt, surface: Surfaces.Felt);
        _opaque.Add(new Vector3(0, -keysHeight - 0.02f, keysLength / 2 + 0.01f), new Vector3(halfBoard + 0.04f, 0.02f, keysLength / 2 + 0.03f), Colors.KeyCase, surface: Surfaces.Lacquer());
        var cheek = MathF.Min(0.14f, _unit * 0.45f);
        foreach (var side in (ReadOnlySpan<float>)[-1, 1])
        {
            _opaque.Add(new Vector3(side * (halfBoard + cheek + 0.004f), -keysHeight / 2 + 0.03f * _unit, keysLength / 2 + 0.01f), new Vector3(cheek, keysHeight / 2 + 0.06f * _unit, keysLength / 2 + 0.03f),
                Colors.KeyCase, shape: BoxShape.Rounded, surface: Surfaces.Lacquer(MathF.Min(0.03f, cheek * 0.3f)));
        }
    }

    /// <summary>Words on the keys' near ends: the computer key that plays each, the octave on every C.</summary>
    private void DrawKeyNames()
    {
        var label = Options.KeyLabel;
        if (label is null && !Options.OctaveNames) return;
        for (var pitch = _keys.Lowest; pitch <= _keys.Highest; pitch++)
        {
            var black = KeyLayout.IsBlack(pitch);
            var word = label?.Invoke(pitch);
            var octave = Options.OctaveNames && !black && word is not { Length: > 0 } ? _octaves[pitch] : "";
            if (word is not { Length: > 0 } && octave.Length == 0) continue;
            var length = (black ? BlackLength : WhiteLength) * _unit;
            var top = (black ? BlackRise * _unit : 0) - ((Options.Pressed?.IsDown(pitch) ?? false) ? Travel * _unit : 0);
            if (!_lane.Project(new Vector3(X(pitch), top + 0.002f, length * 0.82f), _width, _height, out var p, out var scale)) continue;
            var px = Math.Clamp(_unit * 34 * scale, 8, 22) * _textScale;
            var ink = black ? Colors.InkOnBlack : Colors.InkOnWhite;
            if (word is { Length: > 0 }) _text.AddCentered(word, p.X, p.Y, px, ink, face: 1);
            else _text.AddCentered(octave, p.X, p.Y, px * 0.85f, ink with { W = 0.7f });
        }
    }

    // ---------------- words ----------------

    private void DrawHud(Chart chart, double time)
    {
        Vector2? verdictAt = _lane.Project(new Vector3(0, 0.7f, 0), _width, _height, out var at, out _) ? at : null;
        _hud.Draw(chart, time, _width, _height, _textScale, Options.Texts, Options.Theory, named: default, necks: null, Results, verdictAt);
    }

    public void Dispose()
    {
        _opaque.Dispose();
        _translucent.Dispose();
        _light.Dispose();
        _backdrop.Dispose();
        foreach (var body in _bodies) body.Dispose();
        _text.Dispose();
    }
}
