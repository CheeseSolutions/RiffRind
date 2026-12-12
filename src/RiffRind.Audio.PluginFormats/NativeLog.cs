namespace RiffRind.Audio.PluginFormats;

/// <summary>Messages plugins logged (warnings and errors), for the UI. Control thread.</summary>
public static class NativeLog
{
    private static readonly Queue<string> Lines = new();
    public static void Add(string line)
    {
        lock (Lines)
        {
            Lines.Enqueue(line);
            while (Lines.Count > 50) Lines.Dequeue();
        }
    }
    public static string[] Take()
    {
        lock (Lines)
        {
            var all = Lines.ToArray();
            Lines.Clear();
            return all;
        }
    }
}
