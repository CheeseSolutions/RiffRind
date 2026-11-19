using System.Numerics;

namespace Fretbuzz.Render;

public enum DrawKind : byte { Rect, Text, Image }

/// <summary>One entry of a <see cref="DrawList"/>.</summary>
public struct DrawCommand
{
    public DrawKind Kind;
    /// <summary>Rect and Image: the rectangle. Text: X and Y are the top-left corner of the line.</summary>
    public RectF Rect;
    /// <summary>Nothing is drawn outside it.</summary>
    public RectF Clip;
    public Vector4 Color;
    /// <summary>Rect: corner radius.</summary>
    public float Radius;
    /// <summary>Rect: 0 fills it; otherwise only an outline this thick, inside the rectangle.</summary>
    public float Stroke;
    /// <summary>Text: font size in pixels.</summary>
    public float Px;
    public int Face;
    internal int TextStart, TextLength;
    public TextureHandle Texture;
}

/// <summary>
/// What a 2D layer wants drawn, in order, in pixels (y down): rounded rectangles, text and images, each with a clip
/// rectangle. It only records, so UI code runs and is tested without a graphics context; a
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

    public void Rect(RectF rect, Vector4 color, float radius = 0)
    {
        if (rect.IsEmpty || color.W <= 0) return;
        ref var c = ref Add(DrawKind.Rect);
        c.Rect = rect;
        c.Color = color;
        c.Radius = Math.Min(radius, Math.Min(rect.W, rect.H) / 2);
    }

    /// <summary>An outline <paramref name="thickness"/> wide, inside <paramref name="rect"/>.</summary>
    public void Border(RectF rect, Vector4 color, float thickness, float radius = 0)
    {
        if (rect.IsEmpty || color.W <= 0 || thickness <= 0) return;
        ref var c = ref Add(DrawKind.Rect);
        c.Rect = rect;
        c.Color = color;
        c.Radius = Math.Min(radius, Math.Min(rect.W, rect.H) / 2);
        c.Stroke = thickness;
    }

    /// <summary>A line of text with its top-left corner at (x, y), <paramref name="px"/> pixels high.</summary>
    public void Text(ReadOnlySpan<char> text, float x, float y, float px, Vector4 color, int face = 0)
    {
        if (text.IsEmpty || color.W <= 0) return;
        if (_charCount + text.Length > _chars.Length) Array.Resize(ref _chars, Math.Max(_chars.Length * 2, _charCount + text.Length));
        text.CopyTo(_chars.AsSpan(_charCount));
        ref var c = ref Add(DrawKind.Text);
        c.Rect = new RectF(x, y, 0, px);
        c.Color = color;
        c.Px = px;
        c.Face = face;
        c.TextStart = _charCount;
        c.TextLength = text.Length;
        _charCount += text.Length;
    }

    /// <summary>A texture stretched over <paramref name="rect"/>, multiplied by <paramref name="tint"/>.</summary>
    public void Image(TextureHandle texture, RectF rect, Vector4 tint)
    {
        if (rect.IsEmpty || !texture.IsValid) return;
        ref var c = ref Add(DrawKind.Image);
        c.Rect = rect;
        c.Color = tint;
        c.Texture = texture;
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
