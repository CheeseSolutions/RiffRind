namespace Fretbuzz.Audio.Hosting;

internal static class Vst3Hosting
{
    public static List<NativePluginDescription> Describe(string path) => throw new NotSupportedException("VST3 isn't supported yet");

    public static NativePlugin? Create(string path, string pluginId, out string? error)
    {
        error = "VST3 isn't supported yet";
        return null;
    }
}
