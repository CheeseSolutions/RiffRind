namespace Fretbuzz.Audio.PluginFormats;

/// <summary>How the host names itself to plugins (CLAP's clap_host, VST3's IHostApplication).</summary>
internal static unsafe class HostStrings
{
    public static readonly byte* Name = Utf8.Alloc("Fretbuzz");
    public static readonly byte* Vendor = Utf8.Alloc("Fretbuzz");
    public static readonly byte* Url = Utf8.Alloc("https://codeberg.org/fretbuzz");
    public static readonly byte* Version = Utf8.Alloc("0.6");
}
