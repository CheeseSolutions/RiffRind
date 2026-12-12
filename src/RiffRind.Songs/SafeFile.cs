namespace RiffRind.Songs;

/// <summary>Files the app keeps (settings, tones, progress, caches, a song's added music), written so that a crash can't leave one half-written.</summary>
public static class SafeFile
{
    /// <summary>
    /// Writes <paramref name="text"/> to <paramref name="path"/> atomically (a temporary file beside it, then a
    /// rename), making its folder if it isn't there. The one way such files are written.
    /// </summary>
    public static void Write(string path, string text)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
}
