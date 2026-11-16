using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Fretbuzz.Songs.Rocksmith;

/// <summary>The two ciphers Rocksmith 2014 uses: AES-256-CFB (PSARC table of contents) and AES-256-CTR (SNG files).</summary>
internal static class RsCrypto
{
    /// <summary>The PSARC table of contents: AES-256, CFB with 128-bit feedback, zero IV.</summary>
    public static byte[] PsarcToc(ReadOnlySpan<byte> data, byte[] key, bool encrypt)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        var padded = new byte[(data.Length + 15) / 16 * 16];
        data.CopyTo(padded);
        var iv = new byte[16];
        var result = encrypt ? aes.EncryptCfb(padded, iv, PaddingMode.None, 128) : aes.DecryptCfb(padded, iv, PaddingMode.None, 128);
        return result[..data.Length];
    }

    /// <summary>AES-256-CTR with a big-endian 128-bit counter starting at <paramref name="iv"/> (encrypts and decrypts).</summary>
    public static void Ctr(Span<byte> data, byte[] key, ReadOnlySpan<byte> iv)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        Span<byte> counter = stackalloc byte[16];
        iv.CopyTo(counter);
        var block = new byte[16];
        for (var offset = 0; offset < data.Length; offset += 16)
        {
            aes.EncryptEcb(counter, block, PaddingMode.None);
            var n = Math.Min(16, data.Length - offset);
            for (var i = 0; i < n; i++) data[offset + i] ^= block[i];
            Increment(counter);
        }
    }

    private static void Increment(Span<byte> counter)
    {
        var low = BinaryPrimitives.ReadUInt64BigEndian(counter[8..]) + 1;
        BinaryPrimitives.WriteUInt64BigEndian(counter[8..], low);
        if (low == 0) BinaryPrimitives.WriteUInt64BigEndian(counter, BinaryPrimitives.ReadUInt64BigEndian(counter) + 1);
    }
}
