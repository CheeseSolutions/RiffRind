using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace RiffRind.Render;

/// <summary>
/// What a <see cref="DrawCommand"/> draws. Mask: a texture's red channel as the shape, in the command's colour
/// (icons). Arc: a stroke along a circle.
/// </summary>
public enum DrawKind : byte { Rect, Text, Image, Mask, Arc }

/// <summary>The corner radii of a rectangle, clockwise from the top left. A single number is all four.</summary>
public readonly record struct Corners(float TopLeft, float TopRight, float BottomRight, float BottomLeft)
{
    public Corners(float all) : this(all, all, all, all) { }

    public static implicit operator Corners(float all) => new(all);

    /// <summary>Only the top corners (a header on a card), only the bottom ones, the left or the right.</summary>
    public static Corners Top(float r) => new(r, r, 0, 0);
    public static Corners Bottom(float r) => new(0, 0, r, r);
    public static Corners Left(float r) => new(r, 0, 0, r);
    public static Corners Right(float r) => new(0, r, r, 0);

    public float Largest => Math.Max(Math.Max(TopLeft, TopRight), Math.Max(BottomRight, BottomLeft));

    /// <summary>No radius beyond <paramref name="limit"/> (half the rectangle's shorter side).</summary>
    public Corners AtMost(float limit) => new(Math.Min(TopLeft, limit), Math.Min(TopRight, limit), Math.Min(BottomRight, limit), Math.Min(BottomLeft, limit));
}

/// <summary>One entry of a <see cref="DrawList"/>.</summary>
[SuppressMessage("Design", "CA1051", Justification = "A draw command is plain data in a reused list, recorded every frame without allocating.")]
public struct DrawCommand
{
    public DrawKind Kind;
    /// <summary>Rect, Image and Mask: the rectangle. Text: X and Y are the top-left corner of the line. Arc: the square around its circle.</summary>
    public RectF Rect;
    /// <summary>Nothing is drawn outside it.</summary>
    public RectF Clip;
    /// <summary>The colour; of a gradient, the colour at the top (or the left: <see cref="Sideways"/>).</summary>
    public Vector4 Color;
    /// <summary>A gradient's colour at the bottom (or the right); otherwise the same as <see cref="Color"/>.</summary>
    public Vector4 Color2;
    public bool Sideways;
    /// <summary>Rect, Image and Mask: corner radii.</summary>
    public Corners Corners;
    /// <summary>Rect: 0 fills it; otherwise only an outline this thick, inside the rectangle. Arc: the stroke's thickness.</summary>
    public float Stroke;
    /// <summary>Rect: how far its edge fades out to both sides (a shadow); 0 is a sharp edge.</summary>
    public float Soft;
    /// <summary>Rect: turned by this angle (radians, clockwise on screen) around its centre: a line is a thin turned rectangle.</summary>
    public float Rotation;
    /// <summary>Arc: from and to, in degrees counter-clockwise from 3 o'clock.</summary>
    public float FromAngle, ToAngle;
    /// <summary>Text: font size in pixels.</summary>
    public float Px;
    public int Face;
    /// <summary>Text: pixels after every character.</summary>
    public float Tracking;
    internal int TextStart, TextLength;
    public TextureHandle Texture;
    /// <summary>Image and Mask: the part of the texture drawn, in 0..1 from its top left.</summary>
    public RectF Uv;
}

/// <summary>
/// What a 2D layer wants drawn, in order, in pixels (y down): rounded rectangles (filled, outlined, as gradients and
/// shadows), lines, arcs, text, images and icons, each with a clip rectangle. It only records, so UI code runs and is tested without a graphics context; a
/// <see cref="DrawListRenderer"/> draws it. Filling it doesn't allocate once its buffers have grown to the UI's size.
/// </summary>
public sealed class DrawList
{
    private static readonly RectF Everything = new(-1e7f, -1e7f, 2e7f, 2e7f);
    private DrawCommand[] _commands = new DrawCommand[1024];
    private char[] _chars = new char[8192];
    private readonly RectF[] _clips = new RectF[32];
    private int _count, _charCount, _clipDepth;

    public int Count => _count;
    public ref readonly DrawCommand this[int index] => ref _commands[index];
    public ReadOnlySpan<DrawCommand> Commands => _commands.AsSpan(0, _count);
    /// <summary>The text of a <see cref="DrawKind.Text"/> command.</summary>
    public ReadOnlySpan<char> TextOf(in DrawCommand command) => _chars.AsSpan(command.TextStart, command.TextLength);
    /// <summary>The clip rectangle new commands get.</summary>
    public RectF Clip => _clipDepth == 0 ? Everything : _clips[_clipDepth - 1];

    public void Clear() => _count = _charCount = _clipDepth = 0;

    /// <summary>Clips what follows to <paramref name="rect"/> (and to the clips already pushed) until <see cref="PopClip"/>.</summary>
    public void PushClip(RectF rect)
    {
        if (_clipDepth == _clips.Length) throw new InvalidOperationException("Too many nested clip rectangles.");
        _clips[_clipDepth] = Clip.Intersect(rect);
        _clipDepth++;
    }

    public void PopClip()
    {
        if (_clipDepth == 0) throw new InvalidOperationException("PopClip without PushClip.");
        _clipDepth--;
    }

    public void Rect(RectF rect, Vector4 color, Corners corners = default)
    {
        if (rect.IsEmpty || color.W <= 0) return;
        ref var c = ref Add(DrawKind.Rect);
        c.Rect = rect;
        c.Color = c.Color2 = color;
        c.Corners = corners.AtMost(Math.Min(rect.W, rect.H) / 2);
    }

    /// <summary>A rectangle fading from <paramref name="from"/> at the top to <paramref name="to"/> at the bottom (<paramref name="sideways"/>: left to right).</summary>
    public void Gradient(RectF rect, Vector4 from, Vector4 to, Corners corners = default, bool sideways = false)
    {
        if (rect.IsEmpty || (from.W <= 0 && to.W <= 0)) return;
        ref var c = ref Add(DrawKind.Rect);
        c.Rect = rect;
        c.Color = from;
        c.Color2 = to;
        c.Sideways = sideways;
        c.Corners = corners.AtMost(Math.Min(rect.W, rect.H) / 2);
    }

    /// <summary>
    /// The shadow of a rectangle: its shape moved by (<paramref name="dx"/>, <paramref name="dy"/>), its edge fading
    /// over <paramref name="blur"/> pixels to each side. Drawn before what casts it.
    /// </summary>
    public void Shadow(RectF rect, Vector4 color, Corners corners, float blur, float dx = 0, float dy = 0)
    {
        if (rect.IsEmpty || color.W <= 0) return;
        ref var c = ref Add(DrawKind.Rect);
        c.Rect = rect with { X = rect.X + dx, Y = rect.Y + dy };
        c.Color = c.Color2 = color;
        c.Corners = corners.AtMost(Math.Min(rect.W, rect.H) / 2);
        c.Soft = Math.Max(0, blur);
    }

    /// <summary>An outline <paramref name="thickness"/> wide, inside <paramref name="rect"/>.</summary>
    public void Border(RectF rect, Vector4 color, float thickness, Corners corners = default)
    {
        if (rect.IsEmpty || color.W <= 0 || thickness <= 0) return;
        ref var c = ref Add(DrawKind.Rect);
        c.Rect = rect;
        c.Color = c.Color2 = color;
        c.Corners = corners.AtMost(Math.Min(rect.W, rect.H) / 2);
        c.Stroke = thickness;
    }

    /// <summary>A straight line from (x0, y0) to (x1, y1), <paramref name="thickness"/> wide, with round ends.</summary>
    public void Line(float x0, float y0, float x1, float y1, Vector4 color, float thickness)
    {
        if (color.W <= 0 || thickness <= 0) return;
        float dx = x1 - x0, dy = y1 - y0;
        var length = MathF.Sqrt(dx * dx + dy * dy);
        ref var c = ref Add(DrawKind.Rect);
        c.Rect = new RectF((x0 + x1) / 2 - (length + thickness) / 2, (y0 + y1) / 2 - thickness / 2, length + thickness, thickness);
        c.Color = c.Color2 = color;
        c.Corners = thickness / 2;
        c.Rotation = MathF.Atan2(dy, dx);
    }

    /// <summary>
    /// A stroke along the circle of <paramref name="radius"/> around (cx, cy), from <paramref name="fromDegrees"/> to
    /// <paramref name="toDegrees"/> (counter-clockwise from 3 o'clock, either order), with round ends.
    /// </summary>
    public void Arc(float cx, float cy, float radius, float fromDegrees, float toDegrees, Vector4 color, float thickness)
    {
        if (color.W <= 0 || thickness <= 0 || radius <= 0) return;
        ref var c = ref Add(DrawKind.Arc);
        var reach = radius + thickness / 2;
        c.Rect = new RectF(cx - reach, cy - reach, 2 * reach, 2 * reach);
        c.Color = c.Color2 = color;
        c.Stroke = thickness;
        c.FromAngle = Math.Min(fromDegrees, toDegrees);
        c.ToAngle = Math.Max(fromDegrees, toDegrees);
    }

    /// <summary>A line of text with its top-left corner at (x, y), <paramref name="px"/> pixels high.</summary>
    /// <param name="tracking">Pixels of room after every character (display type set wide).</param>
    /// <param name="upper">In capitals.</param>
    public void Text(ReadOnlySpan<char> text, float x, float y, float px, Vector4 color, int face = 0, float tracking = 0, bool upper = false)
    {
        if (text.IsEmpty || color.W <= 0) return;
        if (_charCount + text.Length > _chars.Length) Array.Resize(ref _chars, Math.Max(_chars.Length * 2, _charCount + text.Length));
        if (upper) text.ToUpperInvariant(_chars.AsSpan(_charCount, text.Length));
        else text.CopyTo(_chars.AsSpan(_charCount));
        ref var c = ref Add(DrawKind.Text);
        c.Rect = new RectF(x, y, 0, px);
        c.Color = c.Color2 = color;
        c.Px = px;
        c.Face = face;
        c.Tracking = tracking;
        c.TextStart = _charCount;
        c.TextLength = text.Length;
        _charCount += text.Length;
    }

    private static readonly RectF WholeTexture = new(0, 0, 1, 1);

    /// <summary>The tint that leaves a picture's own colours as they are.</summary>
    public static readonly Vector4 NoTint = Vector4.One;

    /// <summary>A texture stretched over <paramref name="rect"/>, multiplied by <paramref name="tint"/>.</summary>
    public void Image(TextureHandle texture, RectF rect, Vector4 tint, Corners corners = default) => Image(texture, rect, WholeTexture, tint, corners);

    /// <summary>The part <paramref name="uv"/> of a texture (0..1 from its top left) stretched over <paramref name="rect"/>.</summary>
    public void Image(TextureHandle texture, RectF rect, RectF uv, Vector4 tint, Corners corners = default)
    {
        if (rect.IsEmpty || !texture.IsValid) return;
        ref var c = ref Add(DrawKind.Image);
        c.Rect = rect;
        c.Color = c.Color2 = tint;
        c.Texture = texture;
        c.Uv = uv;
        c.Corners = corners.AtMost(Math.Min(rect.W, rect.H) / 2);
    }

    /// <summary>
    /// A shape kept in a texture's red channel (an icon of an atlas: <paramref name="uv"/> is its cell), drawn in
    /// <paramref name="color"/> over <paramref name="rect"/>.
    /// </summary>
    public void Mask(TextureHandle texture, RectF rect, RectF uv, Vector4 color)
    {
        if (rect.IsEmpty || !texture.IsValid || color.W <= 0) return;
        ref var c = ref Add(DrawKind.Mask);
        c.Rect = rect;
        c.Color = c.Color2 = color;
        c.Texture = texture;
        c.Uv = uv;
    }

    private ref DrawCommand Add(DrawKind kind)
    {
        if (_count == _commands.Length) Array.Resize(ref _commands, _commands.Length * 2);
        ref var c = ref _commands[_count++];
        c = default;
        c.Kind = kind;
        c.Clip = Clip;
        return ref c;
    }
}
