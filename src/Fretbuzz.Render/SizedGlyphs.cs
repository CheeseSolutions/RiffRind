using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using StbTrueTypeSharp;

namespace Fretbuzz.Render;

/// <summary>
/// Letters drawn at the very size they are shown at, for the 2D UI: a glyph is rasterized when a size first needs it
/// and kept in an atlas whose texels map one to one onto the screen's pixels, so its edges are as sharp as the
/// rasterizer made them (a letter scaled down from <see cref="Font.BakedPx"/> is a blur of its neighbours' pixels).
/// A glyph is kept at <see cref="Bins"/> positions within a pixel, so letters keep their true distances instead of
/// each being pushed to a whole pixel. The 3D views keep the baked atlas: their text is scaled and turned anyway.
/// </summary>
internal sealed unsafe class SizedGlyphs : IDisposable
{
    public const int Size = 2048;
    /// <summary>How many places within a pixel a glyph is kept at, horizontally.</summary>
    public const int Bins = 3;
    /// <summary>Larger text is drawn from the baked atlas: it is scaled up little or not at all, and would fill this one.</summary>
    public const int MaxPx = 120;
    private const int Pad = 1;

    public readonly record struct Glyph(ushort X, ushort Y, ushort W, ushort H, short Left, short Top);

    private readonly List<GCHandle> _pins = [];
    private readonly List<StbTrueType.stbtt_fontinfo> _fonts = [];
    private readonly Dictionary<ulong, Glyph> _glyphs = [];
    private byte[]? _pixels;
    private int _penX = Pad, _penY = Pad, _rowHeight, _dirtyFrom = int.MaxValue, _dirtyTo;
    private GL? _gl;
    private uint _texture;

    /// <summary>The atlas has no room left: nothing more is added until <see cref="Clear"/>.</summary>
    public bool Full { get; private set; }

    /// <summary>Adds a font file; its number is the order of adding. The bytes are kept: the rasterizer reads them.</summary>
    public int Add(byte[] ttf)
    {
        var pin = GCHandle.Alloc(ttf, GCHandleType.Pinned);
        _pins.Add(pin);
        var info = new StbTrueType.stbtt_fontinfo();
        StbTrueType.stbtt_InitFont(info, (byte*)pin.AddrOfPinnedObject(), 0);
        _fonts.Add(info);
        return _fonts.Count - 1;
    }

    /// <summary>
    /// The glyph of <paramref name="codepoint"/> in font <paramref name="font"/> at <paramref name="px"/> pixels,
    /// <paramref name="bin"/> / <see cref="Bins"/> of a pixel to the right; false when the atlas is full.
    /// </summary>
    public bool TryGet(int font, int codepoint, int px, int bin, out Glyph glyph)
    {
        var key = (ulong)(uint)codepoint | (ulong)(uint)px << 21 | (ulong)(uint)bin << 29 | (ulong)(uint)font << 32;
        if (_glyphs.TryGetValue(key, out glyph)) return true;
        if (Full) return false;
        var info = _fonts[font];
        var scale = StbTrueType.stbtt_ScaleForPixelHeight(info, px);
        var shift = bin / (float)Bins;
        int x0, y0, x1, y1;
        StbTrueType.stbtt_GetCodepointBitmapBoxSubpixel(info, codepoint, scale, scale, shift, 0, &x0, &y0, &x1, &y1);
        int w = x1 - x0, h = y1 - y0;
        if (w <= 0 || h <= 0)
        {
            _glyphs[key] = glyph = default; // a space
            return true;
        }
        if (_penX + w + Pad > Size)
        {
            _penX = Pad;
            _penY += _rowHeight + Pad;
            _rowHeight = 0;
        }
        if (_penY + h + Pad > Size || w + 2 * Pad > Size)
        {
            Full = true;
            return false;
        }
        _pixels ??= new byte[Size * Size];
        fixed (byte* pixels = _pixels)
            StbTrueType.stbtt_MakeCodepointBitmapSubpixel(info, pixels + _penY * Size + _penX, w, h, Size, scale, scale, shift, 0, codepoint);
        _glyphs[key] = glyph = new Glyph((ushort)_penX, (ushort)_penY, (ushort)w, (ushort)h, (short)x0, (short)y0);
        _dirtyFrom = Math.Min(_dirtyFrom, _penY);
        _dirtyTo = Math.Max(_dirtyTo, _penY + h);
        _penX += w + Pad;
        _rowHeight = Math.Max(_rowHeight, h);
        return true;
    }

    /// <summary>Forgets every glyph (when the atlas was full: sizes no longer used make room for the ones that are).</summary>
    public void Clear()
    {
        _glyphs.Clear();
        if (_pixels is not null) Array.Clear(_pixels);
        _penX = _penY = Pad;
        _rowHeight = 0;
        _dirtyFrom = 0;
        _dirtyTo = Size;
        Full = false;
    }

    /// <summary>The atlas as a texture (created once).</summary>
    public uint Texture(GL gl)
    {
        if (_texture != 0) return _texture;
        _gl = gl;
        _texture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _texture);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R8, Size, Size, 0, PixelFormat.Red, PixelType.UnsignedByte, null);
        // One texel is one pixel; linear, for text a caller put between pixels.
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        _dirtyFrom = 0;
        _dirtyTo = _pixels is null ? 0 : Size;
        return _texture;
    }

    /// <summary>Sends the rows that gained glyphs since the last call to the texture.</summary>
    public void Upload()
    {
        if (_texture == 0 || _pixels is null || _dirtyTo <= _dirtyFrom) return;
        _gl!.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        fixed (byte* rows = &_pixels[_dirtyFrom * Size])
            _gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, _dirtyFrom, Size, (uint)(_dirtyTo - _dirtyFrom), PixelFormat.Red, PixelType.UnsignedByte, rows);
        _dirtyFrom = int.MaxValue;
        _dirtyTo = 0;
    }

    public void Dispose()
    {
        if (_texture != 0) _gl!.DeleteTexture(_texture);
        _texture = 0;
        foreach (var pin in _pins) pin.Free();
        _pins.Clear();
        _fonts.Clear();
    }
}
