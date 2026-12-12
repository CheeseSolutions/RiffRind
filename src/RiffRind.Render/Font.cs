using Silk.NET.OpenGL;
using StbTrueTypeSharp;

namespace RiffRind.Render;

/// <summary>
/// Fonts packed into one texture atlas at startup (stb_truetype, 2×2 oversampling, mipmapped): ASCII, Latin-1
/// and a few symbols. Faces: 0 regular, 1 bold, 2 display (<see cref="Display"/>: titles and headings of the menus). Arrows, accidentals and shapes come from a symbols font (the text
/// font has none) and look the same in every face; so do the music symbols of a staff (SMuFL codepoints from Bravura,
/// baked by their em: <see cref="MusicEm"/>). Lookup never allocates. Measuring needs no graphics
/// context (tests lay text out without a window); the texture is created when the first batch draws with the font.
/// </summary>
public sealed unsafe class Font : IDisposable
{
    public const int AtlasSize = 2048;
    /// <summary>Pixel size the glyphs are rendered at; drawing scales from it.</summary>
    public const float BakedPx = 56;
    /// <summary>Where a range's glyphs come from: each face's own font, the symbols font or the music font.</summary>
    private enum Source { Face, Symbols, Music }

    private static readonly (int First, int Count, Source Source)[] Ranges =
    [
        (32, 95, Source.Face), (160, 96, Source.Face),
        (0x100, 128, Source.Face), // Latin Extended-A: ā … ſ (ő, ł, č, ş, ğ, œ: names of songs and artists)
        (0x2013, 2, Source.Face), (0x2018, 6, Source.Face), (0x2022, 1, Source.Face), (0x2026, 1, Source.Face), // – —  ‘ ’ ‚ ‛ “ ”  •  …
        (0x2190, 10, Source.Symbols),  // ← ↑ → ↓ ↔ ↕ ↖ ↗ ↘ ↙
        (0x25B2, 15, Source.Symbols),  // ▲ … ▶ … ▼ … ◀
        (0x266D, 3, Source.Symbols),   // ♭ ♮ ♯
        (0x2713, 1, Source.Symbols),   // ✓
        // SMuFL (Bravura): brace, G and F clefs, time-signature digits, noteheads, dot, flags, accidentals, rests.
        (0xE000, 1, Source.Music), (0xE050, 1, Source.Music), (0xE062, 1, Source.Music), (0xE080, 10, Source.Music),
        (0xE0A2, 3, Source.Music), (0xE1E7, 1, Source.Music), (0xE240, 12, Source.Music), (0xE260, 3, Source.Music),
        (0xE4E3, 6, Source.Music),
    ];
    private const string SymbolsFile = "NotoSansMath-Regular.ttf";
    private const string MusicFile = "Bravura.otf";

    /// <summary>
    /// The em the music symbols are baked at (pixels; a staff is one em high, SMuFL's rule). Their quads are relative
    /// to the pen on the baseline, which is the staff line a symbol belongs to (a notehead's middle, the G clef's G).
    /// </summary>
    public const float MusicEm = BakedPx;

    private GL? _gl;
    private byte[]? _pixels;
    private uint _texture;
    private readonly StbTrueType.stbtt_packedchar[][] _glyphs; // [face * Ranges + range][index]
    private readonly float[] _ascent;
    private float[] _capHeight = [], _xHeight = [];
    public int Faces { get; }
    /// <summary>The same fonts' glyphs at the sizes the 2D UI shows them at (the baked atlas is for the 3D views).</summary>
    internal SizedGlyphs Sized { get; } = new();

    /// <summary>Which of <see cref="Sized"/>'s fonts draws <paramref name="codepoint"/> in <paramref name="face"/>: the face's, or the symbols font; -1 for a character there is no glyph for.</summary>
    internal int SizedFont(int face, int codepoint)
    {
        foreach (var range in Ranges)
        {
            if ((uint)(codepoint - range.First) < (uint)range.Count)
                return range.Source switch { Source.Symbols => Faces, Source.Music => -1, _ => face }; // (the 2D UI draws no music)
        }

        return -1;
    }
    /// <summary>The display face of the default fonts.</summary>
    public const int Display = 2;

    public static string DefaultFolder => Path.Combine(AppContext.BaseDirectory, "fonts");

    /// <param name="files">
    /// TrueType files, one per face; none: Noto Sans regular and bold and Oswald SemiBold from <see cref="DefaultFolder"/>. The symbols
    /// come from Noto Sans Math in <see cref="DefaultFolder"/>.
    /// </param>
    public Font(params string[] files)
    {
        if (files.Length == 0) files = [Path.Combine(DefaultFolder, "NotoSans-Regular.ttf"), Path.Combine(DefaultFolder, "NotoSans-Bold.ttf"), Path.Combine(DefaultFolder, "Oswald-SemiBold.ttf")];
        Faces = files.Length;
        _glyphs = new StbTrueType.stbtt_packedchar[Faces * Ranges.Length][];
        _ascent = new float[Faces];
        _capHeight = new float[Faces];
        _xHeight = new float[Faces];
        var pixels = new byte[AtlasSize * AtlasSize];
        var context = new StbTrueType.stbtt_pack_context();
        fixed (byte* px = pixels)
        {
            StbTrueType.stbtt_PackBegin(context, px, AtlasSize, AtlasSize, 0, 2, null);
            StbTrueType.stbtt_PackSetOversampling(context, 2, 2);
            var symbols = File.ReadAllBytes(Path.Combine(DefaultFolder, SymbolsFile));
            var music = File.ReadAllBytes(Path.Combine(DefaultFolder, MusicFile));
            for (var f = 0; f < Faces; f++)
            {
                var ttf = File.ReadAllBytes(files[f]);
                Sized.Add(ttf); // (font f of the sized glyphs is face f)
                fixed (byte* data = ttf)
                {
                    var info = new StbTrueType.stbtt_fontinfo();
                    StbTrueType.stbtt_InitFont(info, data, 0);
                    int ascent, descent, gap;
                    StbTrueType.stbtt_GetFontVMetrics(info, &ascent, &descent, &gap);
                    var scale = StbTrueType.stbtt_ScaleForPixelHeight(info, BakedPx);
                    _ascent[f] = ascent * scale;
                    int x0, y0, x1, y1;
                    StbTrueType.stbtt_GetCodepointBox(info, 'H', &x0, &y0, &x1, &y1);
                    _capHeight[f] = y1 * scale;
                    StbTrueType.stbtt_GetCodepointBox(info, 'x', &x0, &y0, &x1, &y1);
                    _xHeight[f] = y1 * scale;
                }
                for (var r = 0; r < Ranges.Length; r++)
                {
                    var source = Ranges[r].Source;
                    if (source == Source.Music) continue; // (after every face)
                    if (source == Source.Symbols && f > 0)
                    {
                        _glyphs[f * Ranges.Length + r] = _glyphs[r]; // packed once
                        continue;
                    }
                    _glyphs[f * Ranges.Length + r] = Pack(context, source == Source.Symbols ? symbols : ttf, BakedPx, r);
                }
            }
            // The music symbols last, so that the letters stay where they were in the atlas before there was music;
            // every face finds them. (A negative size is stb_truetype's "the em is this many pixels".)
            for (var r = 0; r < Ranges.Length; r++)
            {
                if (Ranges[r].Source != Source.Music) continue;
                var glyphs = Pack(context, music, -MusicEm, r);
                for (var f = 0; f < Faces; f++) _glyphs[f * Ranges.Length + r] = glyphs;
            }
            StbTrueType.stbtt_PackEnd(context);
            Sized.Add(symbols); // (after the faces)
        }
        _pixels = pixels;
    }

    /// <summary>The atlas as a texture of <paramref name="gl"/>'s context (created once; the pixels are then let go).</summary>
    internal uint Upload(GL gl)
    {
        if (_texture != 0) return _texture;
        _gl = gl;
        _texture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _texture);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        gl.TexImage2D<byte>(TextureTarget.Texture2D, 0, InternalFormat.R8, AtlasSize, AtlasSize, 0, PixelFormat.Red, PixelType.UnsignedByte, _pixels);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        gl.GenerateMipmap(TextureTarget.Texture2D);
        _pixels = null;
        return _texture;
    }

    /// <summary>Distance from the top of a line to the baseline, at <paramref name="px"/> pixels.</summary>
    public float Ascent(int face, float px) => _ascent[face] * px / BakedPx;

    /// <summary>The height of a capital letter and of a lower-case x above the baseline, at <paramref name="px"/> pixels.</summary>
    public float CapHeight(int face, float px) => _capHeight[face] * px / BakedPx;
    public float XHeight(int face, float px) => _xHeight[face] * px / BakedPx;

    /// <summary>
    /// The one rule of where a line's middle is, for centring it on something: the distance from the line's top to
    /// the middle of its letters. Capitals: half their height. Mixed text: between the middle of the capitals and
    /// the middle of the lower-case letters, so neither looks pushed up or down.
    /// </summary>
    public float Middle(int face, float px, bool capitals) =>
        Ascent(face, px) - (capitals ? CapHeight(face, px) / 2 : (CapHeight(face, px) + XHeight(face, px)) / 4);

    private bool Find(int face, int codepoint, out StbTrueType.stbtt_packedchar* glyph)
    {
        for (var r = 0; r < Ranges.Length; r++)
        {
            var index = codepoint - Ranges[r].First;
            if ((uint)index < (uint)Ranges[r].Count)
            {
                fixed (StbTrueType.stbtt_packedchar* g = _glyphs[face * Ranges.Length + r]) glyph = g + index;
                return true;
            }
        }
        glyph = null;
        return false;
    }

    /// <summary>Glyph quad (pixels at <see cref="BakedPx"/>, relative to the pen on the baseline) and its advance.</summary>
    internal bool Quad(int face, int codepoint, ref float penX, out StbTrueType.stbtt_aligned_quad quad)
    {
        quad = default;
        if (!Find(face, codepoint, out _)) return false;
        for (var r = 0; r < Ranges.Length; r++)
        {
            var index = codepoint - Ranges[r].First;
            if ((uint)index >= (uint)Ranges[r].Count) continue;
            float x = penX, y = 0;
            fixed (StbTrueType.stbtt_packedchar* g = _glyphs[face * Ranges.Length + r])
            fixed (StbTrueType.stbtt_aligned_quad* q = &quad)
                StbTrueType.stbtt_GetPackedQuad(g, AtlasSize, AtlasSize, index, &x, &y, q, 0);
            penX = x;
            return true;
        }
        return false;
    }

    /// <summary>The advance of music symbol <paramref name="codepoint"/> on a staff whose em (its height) is <paramref name="em"/> pixels.</summary>
    public float MusicWidth(int codepoint, float em)
    {
        float pen = 0;
        Quad(0, codepoint, ref pen, out _);
        return pen * em / MusicEm;
    }

    /// <summary>The ink of music symbol <paramref name="codepoint"/> relative to its pen on the baseline (pixels at an em of <paramref name="em"/>; y down).</summary>
    public (float X0, float Y0, float X1, float Y1) MusicBox(int codepoint, float em)
    {
        float pen = 0;
        if (!Quad(0, codepoint, ref pen, out var q)) return default;
        var k = em / MusicEm;
        return (q.x0 * k, q.y0 * k, q.x1 * k, q.y1 * k);
    }

    public float Width(ReadOnlySpan<char> text, float px, int face = 0)
    {
        float pen = 0;
        foreach (var c in text) Quad(face, c, ref pen, out _);
        return pen * px / BakedPx;
    }

    /// <summary>
    /// The width of text set as <see cref="DrawList.Text"/> sets it with these: <paramref name="tracking"/> pixels
    /// after every character, in capitals when <paramref name="upper"/>.
    /// </summary>
    public float Width(ReadOnlySpan<char> text, float px, int face, float tracking, bool upper)
    {
        float pen = 0;
        foreach (var c in text) Quad(face, upper ? char.ToUpperInvariant(c) : c, ref pen, out _);
        // (No room after the last character: a centred word stays in the middle.)
        return pen * px / BakedPx + tracking * Math.Max(0, text.Length - 1);
    }

    /// <summary>Range <paramref name="range"/>'s glyphs from <paramref name="font"/>, packed into the atlas at <paramref name="size"/>.</summary>
    private static StbTrueType.stbtt_packedchar[] Pack(StbTrueType.stbtt_pack_context context, byte[] font, float size, int range)
    {
        var glyphs = new StbTrueType.stbtt_packedchar[Ranges[range].Count];
        fixed (byte* data = font)
        fixed (StbTrueType.stbtt_packedchar* g = glyphs)
        {
            if (StbTrueType.stbtt_PackFontRange(context, data, 0, size, Ranges[range].First, Ranges[range].Count, g) == 0)
                throw new InvalidOperationException("The font atlas is full.");
        }

        return glyphs;
    }

    /// <summary>Frees the texture; call while the window's context still exists.</summary>
    public void Dispose()
    {
        if (_texture != 0) _gl!.DeleteTexture(_texture);
        _texture = 0;
        Sized.Dispose();
    }
}
