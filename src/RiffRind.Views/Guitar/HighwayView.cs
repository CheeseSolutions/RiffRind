using System.Numerics;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Play;
using RiffRind.Render;
using RiffRind.Songs.Guitar;

namespace RiffRind.Views.Guitar;

/// <summary>
/// The 3D note highway (M8): the neck lies on the floor (frets across, time running away from the player), notes
/// fly toward the now line at their string's height and fret. The camera frames the frets of the passage being played,
/// close in where the hand stays put and pulled back where the notes wander, and has moved before the notes arrive
/// (<see cref="HighwayCamera"/>). Draws into a <see cref="RenderTarget"/>; nothing allocates per frame.
/// The parts: this file (the frame and the camera), the neck and what lies on it (HighwayView.Neck.cs), chords and
/// notes (HighwayView.Notes.cs), the ghost hands (HighwayView.Hands.cs), the words over the picture (HighwayView.Hud.cs).
/// </summary>
public sealed partial class HighwayView : IChartView, Body.IHandProbe
{
    private const float StringGap = 0.2f, BaseY = 0.14f, Length = 42f;
    /// <summary>The camera's vertical field of view, how much room is left past the nut at the picture's edge (the bar
    /// numbers and the start of the headstock), and past the board's end.</summary>
    private const float Fov = LaneCamera.Fov, EdgeMargin = 1.0f, BoardMargin = 0.45f;
    /// <summary>Neck shown on each side of the framed frets (world units), and how close and how far the camera may go.
    /// The closest still keeps the strings and the labels above the notes clear of the picture's middle.</summary>
    private const float FrameMargin = 0.55f, MinZoom = 0.6f, MaxZoom = 3f;
    /// <summary>The colours it draws in: the stage (<see cref="ViewPalette"/>; brighter in High contrast).</summary>
    public ViewPalette Colors { get; set; } = ViewPalette.Stage;

    private readonly BoxBatch _opaque, _translucent;
    /// <summary>Light: what glows around a thing and what falls from it on others (added to the picture, <see cref="BoxPass.Light"/>).</summary>
    private readonly BoxBatch _light;
    private readonly Backdrop _backdrop;
    /// <summary>The strings once more, for over the picking hand where they are in front of it (<see cref="Draw"/>).</summary>
    private readonly BoxBatch _stringsOver;
    /// <summary>The ghost hands, drawn over everything else in the picture (HighwayView.Hands.cs).</summary>
    private readonly BodyBatch _frettingHand, _pickingHand;
    /// <summary>What the hands press and hold (fingertip pads, the pick): drawn before them, seen through them.</summary>
    private readonly CapsuleBatch _handMarks;
    /// <summary>The tremolo arm and its bridge's hint: drawn before the picking hand and, the arm, again after it.</summary>
    private readonly CapsuleBatch _barBatch;
    private readonly FlatBatch _barPlate;
    /// <summary>The pick: flat, among the strings (they hide what of it is behind them).</summary>
    private readonly FlatBatch _pickShape;
    private readonly TextBatch _text;
    private readonly ChartHud _hud;
    private LaneCamera _lane;
    /// <summary>Technique marks drawn over the picture (bend arrows, vibrato waves), under the text.</summary>
    private readonly ShapeBatch _shapes;
    private readonly char[] _buffer = new char[128];
    private readonly HighwayCamera _camera = new();
    private float _camX, _camWidth = 4, _zoom = 1.1f, _halfView = 3;
    private Vector3 _eye;
    /// <summary>Where bends and vibrato push the strings at the now line this frame (the strings and the fingers on them).</summary>
    private Vector2[] _pulls = new Vector2[8];
    private Matrix4x4 _viewProj;
    /// <summary>The camera, the light and the fog this frame (<see cref="LaneScene"/>).</summary>
    private Scene _scene;
    private int _width, _height;
    private float _textScale;

    public ViewOptions Options { get; set; } = new();
    /// <summary>Detection results to show (hit flashes, missed notes greyed); null shows the chart only.</summary>
    public NoteResults? Results { get; set; }

    public HighwayView(Renderer renderer, Font font)
    {
        _opaque = new BoxBatch(renderer);
        _translucent = new BoxBatch(renderer, 16384);
        _light = new BoxBatch(renderer, 4096);
        _backdrop = new Backdrop(renderer);
        _stringsOver = new BoxBatch(renderer);
        _frettingHand = new BodyBatch(renderer);
        _pickingHand = new BodyBatch(renderer);
        _handMarks = new CapsuleBatch(renderer, 96);
        _barBatch = new CapsuleBatch(renderer, 32);
        _barPlate = new FlatBatch(renderer, 4);
        _pickShape = new FlatBatch(renderer, 32);
        _text = new TextBatch(renderer, font);
        _hud = new ChartHud(_text);
        _shapes = new ShapeBatch(renderer, 16384);
    }

    private float Mirror => Options.LeftHanded ? -1f : 1f;
    private float FretX(float fret) => Mirror * _fretScale.Middle(fret);   // the middle of a fret's space
    private float FretLineX(float fret) => Mirror * _fretScale.Wire(fret); // the fret wire (0 = nut)
    private float Speed => Math.Max(2f, Options.NoteSpeed);
    private float Z(double noteTime, double now) => -(float)(noteTime - now) * Speed;
    private double Ahead => Length / Speed;

    /// <summary>The neck's shape this frame (<see cref="ViewOptions.Neck"/> for the chart's strings), and their count.</summary>
    private NeckGeometry _shape;
    /// <summary>Where the neck's frets lie (<see cref="NeckGeometry.Frets"/>).</summary>
    private FretScale _fretScale = FretScale.Classic;
    private int _strings = 6;
    /// <summary>The chart's tremolo bar (drawn as a line of its own: <see cref="DrawBarLine"/>).</summary>
    private GuitarChart? _barOf;
    private GuitarBar _bar = GuitarBar.None;
    private int RowOf(int s, int strings) => Options.LowStringOnTop ? strings - 1 - s : s;
    /// <summary>The height of string <paramref name="s"/> at <paramref name="x"/>: the strings fan out toward the bridge.</summary>
    private float StringY(int s, int strings, float x) => _shape.RowY(RowOf(s, strings), Mirror * x);
    /// <summary>Where the board's curve puts a point at (x, y) in depth: 0 in the middle, behind it toward the edges.</summary>
    private float LineZ(float x, float y) => _shape.ArchZ(y, Mirror * x);
    /// <summary>The side of the strings the board is on, in depth (<see cref="NeckGeometry.Face"/>): +1 toward the
    /// camera, the player's own view; -1 the mirror image. Everything off the strings' plane is placed by it.</summary>
    private float _face = 1;
    private Vector3 Front => new(0, 0, _face);
    /// <summary>The slope of string <paramref name="s"/> across the neck at <paramref name="x"/> (height per unit x):
    /// the strings fan out, so anything lying along a string tilts with it.</summary>
    private float StringSlope(int s, int strings, float x) => StringY(s, strings, x + 0.5f) - StringY(s, strings, x - 0.5f);
    /// <summary>The space between two strings at <paramref name="x"/>.</summary>
    private float GapAt(float x) => _shape.Gap(Mirror * x);
    private Vector4 StringColor(int s, int strings) => Colors.Ink(Options.StringColor(s, strings));

    /// <summary>Draws <paramref name="chart"/> at chart time <paramref name="time"/> into <paramref name="target"/>.</summary>
    void IChartView.Draw(RenderTarget target, int width, int height, Chart chart, double time) => Draw(target, width, height, (GuitarChart)chart, time);

    public void Draw(RenderTarget target, int width, int height, GuitarChart chart, double time)
    {
        _width = width;
        _height = height;
        _textScale = height / 720f;
        target.Begin(width, height, Colors.Background);
        _hud.Colors = Colors;

        _strings = chart.Strings;
        if (!ReferenceEquals(_barOf, chart))
        {
            (_barOf, _bar) = (chart, chart.Part.Bar);
            PlanBarLine(chart);
        }
        _shape = new NeckGeometry(Options.Neck, StringGap, BaseY, chart.Strings, Options.Facing);
        _fretScale = _shape.Frets;
        _face = _shape.Face;
        _frets = Neck.Frets(chart, Options.Frets);
        PlaceEnds(_frets);
        UpdateCamera(chart, time, (float)width / Math.Max(1, height));
        _opaque.Clear();
        _translucent.Clear();
        _light.Clear();
        _stringsOver.Clear();
        _backdrop.Draw(_scene);
        // What the strings do this frame, before anything is drawn on them: pulled by bends, ringing, pressed down by
        // the hands' fingers (or, without hands, where the chart's notes are fretted).
        if (_pulls.Length < chart.Strings) _pulls = new Vector2[chart.Strings];
        if (Options.StringBends) StringPulls(chart, time, _pulls.AsSpan(0, chart.Strings));
        else Array.Clear(_pulls);
        StringRings(chart, time);
        StringPlucks(chart, time);
        ClearPresses(chart.Strings);
        var hidden = Options.HideNotes;
        if (!hidden) LayoutHands(chart, time);
        else (_handsLaid, _handPresence) = (false, 0);
        if (!_handsLaid && !hidden) ChartPresses(chart, time);
        DrawNeck(chart, time);
        if (!hidden)
        {
            DrawHandPositions(chart, time);
            DrawScalePositions(chart, time);
        }
        DrawBeats(chart, time);
        if (!hidden)
        {
            DrawChords(chart, time);
            DrawNotes(chart, time);
            DrawBarLine(time);
            DrawHands(chart);
            if (!_handsLaid && Options.FingerNumbers) ChartFingerLabels(chart, time);
        }
        _opaque.Draw(_scene);
        _translucent.Draw(_scene, BoxPass.Translucent);
        _light.Draw(_scene, BoxPass.Light);
        // What the hands hold and press first: it shows through them.
        _pickShape.Draw(_viewProj);
        _handMarks.Draw(_scene, rim: 0);
        _barPlate.Draw(_viewProj);
        _barBatch.Draw(_scene, rim: 0);
        // The picking hand, at the strings or on the neck to tap.
        // It plays among the strings: a string in front of it is drawn over it again, so a plucking fingertip is seen
        // to reach in behind its string (and from the other side the hand is seen to be behind the strings).
        if (DrawHand(_pickingHand, _handPresence, height, leaveDepth: true))
        {
            // (The tremolo arm again: where it is in front of the hand that holds it, it is seen in front.)
            _barBatch.Draw(_scene, rim: 0);
            _stringsOver.Draw(_scene);
        }
        DrawHand(_frettingHand, _handPresence, height);
        DrawFretNumbers(chart, time);
        DrawHud(chart, time);
        _shapes.Flush(width, height);
        _text.Flush(width, height);
        target.End();
    }

    /// <summary>A hand's body at <paramref name="presence"/> (0: not there, and not worth the pixels: false).
    /// <paramref name="leaveDepth"/>: <see cref="BodyBatch.Draw"/>.</summary>
    private bool DrawHand(BodyBatch hand, float presence, int height, bool leaveDepth = false)
    {
        if (presence <= 0.004f) return false;
        hand.Draw(_scene, Colors.Hand with { W = Colors.Hand.W * presence }, HandBlend, height, Fov, within: HandWithin, trunk: HandTrunk, leaveDepth: leaveDepth);
        return true;
    }

    // ---------------- camera ----------------

    /// <summary>How much of the picture's width (world units along the neck) is kept free on the bridge's side for the picking hand.</summary>
    private const float PickRoom = 2.2f;

    private void UpdateCamera(GuitarChart chart, double time, float aspect)
    {
        // Which frets are in the picture is the camera's business: a path planned for the chart (HighwayCamera).
        _camera.Update(chart, time, Options.Frets);
        // The camera thinks in frets; the neck narrows up high, so the same frets are a narrower picture there.
        float low = _fretScale.Wire(_camera.Low), high = _fretScale.Wire(_camera.High);
        // The picking hand has the bridge's side of the picture to itself: the frets played are framed beside it.
        var pickRoom = Options.Hands ? PickRoom : 0;
        high += pickRoom;
        _camX = Mirror * (low + high) / 2;
        _camWidth = high - low;
        // Close enough that the framed frets (and a little neck on both sides) fill the picture's width at the strings.
        var wanted = _camWidth / 2 + FrameMargin;
        var zoom = wanted / HalfView(1, aspect);
        for (var i = 0; i < 3; i++) zoom *= wanted / HalfView(zoom, aspect);
        zoom = _zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        // Never show empty space past the nut (or past the board's end): slide the picture along the neck instead, which
        // shows more frets at once low on the neck.
        var halfView = _halfView = HalfView(zoom, aspect);
        var along = Mirror * _camX;
        along = MathF.Min(along, _boardEnd + BoardMargin + pickRoom - halfView);
        along = MathF.Max(along, halfView - EdgeMargin);
        _camX = Mirror * along;
        // Looking far down the neck puts the strings near the bottom of the picture: none of it is left empty.
        // With the ghost hands the camera looks a little further down: room under the strings for the palm and the thumb.
        _lane.Look(_camX, zoom, aspect, Options.Hands ? HandRoom * zoom : 0);
        (_eye, _viewProj) = (_lane.Eye, _lane.ViewProj);
        _scene = LaneScene.Of(_lane, Colors, Length, _width, _height);
    }

    /// <summary>Half the picture's width at the strings for a zoom: from the strings' depth in front of the camera.</summary>
    private static float HalfView(float zoom, float aspect) => LaneCamera.HalfView(zoom, aspect, BaseY);

    private bool Project(Vector3 world, out Vector2 screen, out float scale) => _lane.Project(world, _width, _height, out screen, out scale);

    public void Dispose()
    {
        _opaque.Dispose();
        _translucent.Dispose();
        _light.Dispose();
        _backdrop.Dispose();
        _stringsOver.Dispose();
        _frettingHand.Dispose();
        _pickingHand.Dispose();
        _handMarks.Dispose();
        _barBatch.Dispose();
        _barPlate.Dispose();
        _pickShape.Dispose();
        _text.Dispose();
        _shapes.Dispose();
    }
}
