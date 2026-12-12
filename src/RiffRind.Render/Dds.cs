using System.Buffers.Binary;

namespace RiffRind.Render;

/// <summary>
/// DirectDraw Surface pictures compressed as DXT1, DXT3 or DXT5 (BC1 to BC3): the first, largest image of the file.
/// Blocks of 4×4 pixels: two 5:6:5 colours and a 2-bit choice per pixel between them and two mixes; DXT3 and DXT5 put
/// 8 bytes of alpha before each block (DXT5's is two values and 3-bit choices; DXT3's alpha is read as opaque: a cover has none).
/// </summary>
internal static class Dds
{
    private const int HeaderSize = 128;

    public static bool Is(ReadOnlySpan<byte> file) => file.Length > HeaderSize && file[0] == 'D' && file[1] == 'D' && file[2] == 'S' && file[3] == ' ';

    public static Picture? Decode(ReadOnlySpan<byte> file)
    {
        if (!Is(file)) return null;
        var height = BinaryPrimitives.ReadInt32LittleEndian(file[12..]);
        var width = BinaryPrimitives.ReadInt32LittleEndian(file[16..]);
        var format = file.Slice(84, 4);
        var alphaBytes = format.SequenceEqual("DXT1"u8) ? 0 : format.SequenceEqual("DXT5"u8) || format.SequenceEqual("DXT3"u8) ? 8 : -1;
        if (alphaBytes < 0 || width is <= 0 or > 8192 || height is <= 0 or > 8192) return null;
        var interpolatedAlpha = format.SequenceEqual("DXT5"u8);
        int blocksX = (width + 3) / 4, blocksY = (height + 3) / 4, blockSize = 8 + alphaBytes;
        if (file.Length < HeaderSize + (long)blocksX * blocksY * blockSize) return null;
        var pixels = new byte[width * height * 4];
        Span<byte> colors = stackalloc byte[16];
        Span<byte> alphas = stackalloc byte[8];
        var data = file[HeaderSize..];
        for (var by = 0; by < blocksY; by++)
        {
            for (var bx = 0; bx < blocksX; bx++)
            {
                var block = data.Slice((by * blocksX + bx) * blockSize, blockSize);
                ulong alphaBits = 0;
                if (interpolatedAlpha)
                {
                    alphas[0] = block[0];
                    alphas[1] = block[1];
                    for (var i = 2; i < 8; i++)
                    {
                        alphas[i] = alphas[0] > alphas[1]
                            ? (byte)(((8 - i) * alphas[0] + (i - 1) * alphas[1]) / 7)
                            : i < 6 ? (byte)(((6 - i) * alphas[0] + (i - 1) * alphas[1]) / 5) : i == 6 ? (byte)0 : (byte)255;
                    }

                    for (var i = 0; i < 6; i++) alphaBits |= (ulong)block[2 + i] << (8 * i);
                }
                var color = block[alphaBytes..];
                ushort c0 = BinaryPrimitives.ReadUInt16LittleEndian(color), c1 = BinaryPrimitives.ReadUInt16LittleEndian(color[2..]);
                Expand(c0, colors);
                Expand(c1, colors[4..]);
                // Four colours, or (DXT1 with the first not above the second) three and a transparent one.
                var four = alphaBytes > 0 || c0 > c1;
                for (var k = 0; k < 3; k++)
                {
                    colors[8 + k] = four ? (byte)((2 * colors[k] + colors[4 + k] + 1) / 3) : (byte)((colors[k] + colors[4 + k]) / 2);
                    colors[12 + k] = four ? (byte)((colors[k] + 2 * colors[4 + k] + 1) / 3) : (byte)0;
                }
                colors[11] = 255;
                colors[15] = four ? (byte)255 : (byte)0;
                var choices = BinaryPrimitives.ReadUInt32LittleEndian(color[4..]);
                for (var p = 0; p < 16; p++)
                {
                    int x = bx * 4 + p % 4, y = by * 4 + p / 4;
                    if (x >= width || y >= height) continue;
                    var from = colors.Slice((int)(choices >> (2 * p) & 3) * 4, 4);
                    var to = pixels.AsSpan((y * width + x) * 4, 4);
                    from.CopyTo(to);
                    if (interpolatedAlpha) to[3] = alphas[(int)(alphaBits >> (3 * p) & 7)];
                }
            }
        }

        return new Picture(pixels, width, height, 4);
    }

    /// <summary>A 5:6:5 colour as red, green, blue, opaque.</summary>
    private static void Expand(ushort c, Span<byte> rgba)
    {
        int r = c >> 11 & 31, g = c >> 5 & 63, b = c & 31;
        rgba[0] = (byte)(r << 3 | r >> 2);
        rgba[1] = (byte)(g << 2 | g >> 4);
        rgba[2] = (byte)(b << 3 | b >> 2);
        rgba[3] = 255;
    }
}
