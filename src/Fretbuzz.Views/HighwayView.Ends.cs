using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.Views;

/// <summary>
/// The neck's two ends: past the nut a headstock standing behind the strings (an open-book Les Paul one, the strings
/// fanning out to their tuner posts, half on each side), past the last fret the end of the board and a plain bridge
/// where the strings end. Along the neck in <see cref="FretScale"/> units from the nut (negative: the headstock).
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>How far the board runs past its last fret, and where the bridge and the tailpiece lie past the board's end.</summary>
    private const float Overhang = 0.3f, BoardToBridge = 0.5f, BridgeToTail = 0;
    /// <summary>The headstock's tuner posts: the first one past the nut, the space between two, and how steeply the
    /// strings fan out to them (height per unit along: the same for all, so they never cross).</summary>
    private const float FirstPost = 0.4f, PostStep = 0.38f, PostFan = 0.09f;
    private static readonly Vector4 HeadstockColor = new(0.13f, 0.11f, 0.11f, 1), Metal = new(0.74f, 0.74f, 0.78f, 1);

    /// <summary>Where the board ends, the bridge and the strings' end (the bridge) this frame (along the neck; set by <see cref="Draw"/>).</summary>
    private float _boardEnd, _bridge, _tail;

    private void PlaceEnds(int frets)
    {
        _boardEnd = FretScale.Wire(frets) + Overhang;
        _bridge = _boardEnd + BoardToBridge;
        _tail = _bridge + BridgeToTail;
    }

    /// <summary>The tuner post of the string on row <paramref name="row"/>: the lower half of the rows goes to posts
    /// below, the upper half above, the inner strings to the posts nearest the nut.</summary>
    private Vector2 Post(int row, int strings)
    {
        var below = strings - strings / 2; // rows 0 .. below-1 go down
        var down = row < below;
        var fromMiddle = down ? below - 1 - row : row - below;
        var along = -(FirstPost + PostStep * fromMiddle);
        return new Vector2(along, _shape.RowY(row, 0) + (down ? 1 : -1) * PostFan * along);
    }

    /// <summary>How far behind the strings the ends' faces stand: behind the deepest string of the board's curve.</summary>
    private float FaceZ(float along) =>
        MathF.Min(_shape.ArchZ(_shape.RowY((_strings - 1) / 2f, along), along), _shape.ArchZ(_shape.RowY(0, along), along)) - 0.06f;

    private void DrawEnds(int strings)
    {
        DrawHeadstock(strings);
        DrawBridge(strings);
    }

    private void DrawHeadstock(int strings)
    {
        float low = float.MaxValue, high = float.MinValue, far = 0;
        for (var row = 0; row < strings; row++)
        {
            var p = Post(row, strings);
            low = MathF.Min(low, p.Y);
            high = MathF.Max(high, p.Y);
            far = MathF.Min(far, p.X);
        }
        var face = FaceZ(0);
        // The open book: narrow at the nut, widest at the far posts, a notch in the end.
        float start = -0.02f, end = far - 0.32f, narrow = 0.1f, wide = 0.16f;
        float nutLow = _shape.RowY(0, 0) - narrow, nutHigh = _shape.RowY(strings - 1, 0) + narrow;
        Plate(start, end, nutLow, low - wide, nutHigh, high + wide, face, HeadstockColor);
        for (var row = 0; row < strings; row++)
        {
            var p = Post(row, strings);
            _opaque.Add(new Vector3(Mirror * p.X, p.Y, face + 0.03f), new Vector3(0.06f, 0.06f, 0.03f), Metal, shape: BoxShape.Disc);
        }
    }

    /// <summary>Past the board's end the strings run to a plain bridge, a saddle under each, where they end. No body:
    /// a coloured one draws the eye away from the notes (user's call).</summary>
    private void DrawBridge(int strings)
    {
        var face = FaceZ(_bridge);
        float bottom = _shape.RowY(0, _bridge) - 0.1f, upper = _shape.RowY(strings - 1, _bridge) + 0.1f;
        var strung = _shape.ArchZ(_shape.RowY((strings - 1) / 2f, _bridge), _bridge);
        _opaque.Add(new Vector3(Mirror * _bridge, (bottom + upper) / 2, (face + strung) / 2 - 0.02f), new Vector3(0.06f, (upper - bottom) / 2, (strung - face) / 2), Metal);
        for (var row = 0; row < strings; row++)
        {
            var y = _shape.RowY(row, _bridge);
            _opaque.Add(new Vector3(Mirror * _bridge, y, _shape.ArchZ(y, _bridge) - 0.025f), new Vector3(0.07f, 0.035f, 0.02f), (Metal * 1.1f) with { W = 1 });
        }
    }

    /// <summary>A flat plate behind the strings from <paramref name="along0"/> to <paramref name="along1"/>, its lower and
    /// upper edges running straight from (low0, high0) to (low1, high1): narrow strips, each as tall as the plate there.</summary>
    private void Plate(float along0, float along1, float low0, float low1, float high0, float high1, float z, Vector4 color)
    {
        const int Strips = 24;
        var step = (along1 - along0) / Strips;
        for (var i = 0; i < Strips; i++)
        {
            var u = (i + 0.5f) / Strips;
            float low = low0 + (low1 - low0) * u, high = high0 + (high1 - high0) * u;
            _opaque.Add(new Vector3(Mirror * (along0 + step * (i + 0.5f)), (low + high) / 2, z),
                new Vector3(MathF.Abs(step) / 2 + 0.002f, (high - low) / 2, 0.04f), color);
        }
    }
}
