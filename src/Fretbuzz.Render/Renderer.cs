using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// The window's graphics context: what batches, fonts and render targets are created with. It hides the graphics
/// API (OpenGL 3.3 through Silk.NET, ADR 0010), which no other project sees. Main thread only; it lives as long as
/// its <see cref="GameWindow"/>.
/// </summary>
public sealed class Renderer
{
    internal GL Gl { get; }

    internal Renderer(GL gl) => Gl = gl;

    /// <summary>
    /// A texture of a decoded picture, for <see cref="DrawList.Image(TextureHandle, RectF, System.Numerics.Vector4, Corners)"/>
    /// (colour) or <see cref="DrawList.Mask"/> (a shape). With <paramref name="mipmaps"/> it stays smooth when drawn
    /// much smaller than it is. Free it with <see cref="Delete"/> while the window exists.
    /// </summary>
    public unsafe TextureHandle CreateTexture(Picture picture, bool mipmaps = true)
    {
        var gl = Gl;
        var id = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, id);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        var (inner, format) = picture.Channels == 1 ? (InternalFormat.R8, PixelFormat.Red) : (InternalFormat.Rgba8, PixelFormat.Rgba);
        // Textures are bottom row first here (as what a render target was drawn into): the rows go up in turned order.
        var stride = picture.Width * picture.Channels;
        var turned = new byte[picture.Pixels.Length];
        for (var y = 0; y < picture.Height; y++) picture.Pixels.AsSpan(y * stride, stride).CopyTo(turned.AsSpan((picture.Height - 1 - y) * stride));
        gl.TexImage2D<byte>(TextureTarget.Texture2D, 0, inner, (uint)picture.Width, (uint)picture.Height, 0, format, PixelType.UnsignedByte, turned);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)(mipmaps ? TextureMinFilter.LinearMipmapLinear : TextureMinFilter.Linear));
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        if (mipmaps) gl.GenerateMipmap(TextureTarget.Texture2D);
        return new TextureHandle(id);
    }

    /// <summary>Frees a texture of <see cref="CreateTexture"/>.</summary>
    public void Delete(TextureHandle texture)
    {
        if (texture.IsValid) Gl.DeleteTexture(texture.Id);
    }
}

/// <summary>
/// A decoded picture: rows from the top, <see cref="Channels"/> bytes a pixel (4: red, green, blue, alpha, not
/// premultiplied; 1: a shape's coverage). Decoding needs no graphics context: it can run off the main thread, only
/// <see cref="Renderer.CreateTexture"/> can't.
/// </summary>
public sealed record Picture(byte[] Pixels, int Width, int Height, int Channels)
{
    /// <summary>Decodes a PNG, a JPEG or a DDS (DXT1, DXT3, DXT5: what games keep covers in) as colour; null when it is none of them, or broken.</summary>
    public static Picture? Decode(ReadOnlySpan<byte> file) => Dds.Is(file) ? Dds.Decode(file) : Decode(file, StbImageSharp.ColorComponents.RedGreenBlueAlpha);

    /// <summary>Decodes a PNG or JPEG as one channel (its grey value): a mask, as the icon atlas is.</summary>
    public static Picture? DecodeMask(ReadOnlySpan<byte> file) => Decode(file, StbImageSharp.ColorComponents.Grey);

    private static Picture? Decode(ReadOnlySpan<byte> file, StbImageSharp.ColorComponents channels)
    {
        try
        {
            var image = StbImageSharp.ImageResult.FromMemory(file.ToArray(), channels);
            return new Picture(image.Data, image.Width, image.Height, channels == StbImageSharp.ColorComponents.Grey ? 1 : 4);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null;
        }
    }
}

/// <summary>A texture on the graphics card, e.g. what a <see cref="RenderTarget"/> was drawn into.</summary>
public readonly record struct TextureHandle
{
    internal uint Id { get; }

    internal TextureHandle(uint id) => Id = id;

    public bool IsValid => Id != 0;
}

/// <summary>A rectangle, y down. The unit is the caller's (pixels in a <see cref="DrawList"/>).</summary>
public readonly record struct RectF(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public float CenterX => X + W / 2;
    public float CenterY => Y + H / 2;
    public bool IsEmpty => W <= 0 || H <= 0;

    public bool Contains(float x, float y) => x >= X && x < Right && y >= Y && y < Bottom;

    /// <summary>The rectangle shrunk by <paramref name="x"/> on the left and right and <paramref name="y"/> on the top and bottom.</summary>
    public RectF Inset(float x, float y) => new(X + x, Y + y, Math.Max(0, W - 2 * x), Math.Max(0, H - 2 * y));

    public RectF Inset(float all) => Inset(all, all);

    /// <summary>The part both rectangles cover (empty when they don't overlap).</summary>
    public RectF Intersect(RectF other)
    {
        float x0 = Math.Max(X, other.X), y0 = Math.Max(Y, other.Y);
        float x1 = Math.Min(Right, other.Right), y1 = Math.Min(Bottom, other.Bottom);
        return new(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }
}
