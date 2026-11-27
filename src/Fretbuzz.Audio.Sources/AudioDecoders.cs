namespace Fretbuzz.Audio.Sources;

/// <summary>A decoder for one kind of audio file.</summary>
/// <param name="Extensions">The file extensions it reads (lower case, without the dot); the first names the format.</param>
/// <param name="Open">Opens a stream for decoding; the reader owns the stream.</param>
/// <param name="UserFiles">Whether a user can pick such a file (music added to a chart), not only find it inside a song.</param>
public sealed record AudioFormat(IReadOnlyList<string> Extensions, Func<Stream, IAudioReader> Open, bool UserFiles = true);

/// <summary>The audio decoders the app offers (composed at the edge, like the song formats; ADR 0011).</summary>
public sealed class AudioDecoders(IReadOnlyList<AudioFormat> formats)
{
    public IReadOnlyList<AudioFormat> Formats { get; } = formats;

    /// <summary>The extensions of music a user can add to a chart.</summary>
    public IReadOnlyList<string> UserExtensions { get; } = [.. formats.Where(f => f.UserFiles).SelectMany(f => f.Extensions)];

    public AudioFormat? FormatOf(string extension)
    {
        var ext = extension.TrimStart('.').ToLowerInvariant();
        foreach (var f in Formats) if (f.Extensions.Contains(ext)) return f;
        return null;
    }

    /// <summary>Opens <paramref name="stream"/> as <paramref name="format"/> (an extension). Throws <see cref="NotSupportedException"/> for a format nobody reads.</summary>
    public IAudioReader Open(Stream stream, string format)
    {
        if (FormatOf(format) is { } f) return f.Open(stream);
        stream.Dispose();
        throw new NotSupportedException($"audio format \"{format}\" isn't supported");
    }

    /// <summary>Opens an audio file by its extension.</summary>
    public IAudioReader Open(string path) => Open(File.OpenRead(path), Path.GetExtension(path));
}
