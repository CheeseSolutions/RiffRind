using System.Diagnostics;

namespace Fretbuzz.App;

/// <summary>The desktop's file manager.</summary>
internal static class FileManager
{
    /// <summary>Creates <paramref name="folder"/> if needed and opens it in the file manager. Returns an error or null.</summary>
    public static string? OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var opener = OperatingSystem.IsWindows() ? "explorer" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
            var start = new ProcessStartInfo(opener) { UseShellExecute = false };
            start.ArgumentList.Add(folder);
            Process.Start(start)?.Dispose();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return $"Could not open {folder}: {e.Message}";
        }
    }
}
