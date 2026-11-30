using System.Runtime.InteropServices;
using System.Text;

namespace Fretbuzz.Audio.PluginFormats;

/// <summary>C strings for both plugin formats.</summary>
internal static unsafe class Utf8
{
    public static byte* Alloc(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        var p = (byte*)NativeMemory.Alloc((nuint)bytes.Length + 1);
        bytes.AsSpan().CopyTo(new Span<byte>(p, bytes.Length));
        p[bytes.Length] = 0;
        return p;
    }

    public static string Read(byte* p) => p == null ? "" : Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(p));

    public static string Read(byte* p, int capacity)
    {
        var span = new ReadOnlySpan<byte>(p, capacity);
        var end = span.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? span : span[..end]);
    }
}
