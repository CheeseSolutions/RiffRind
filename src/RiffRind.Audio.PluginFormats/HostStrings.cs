namespace RiffRind.Audio.PluginFormats;

/// <summary>How the host names itself to plugins (CLAP's clap_host, VST3's IHostApplication).</summary>
internal static unsafe class HostStrings
{
    public static readonly byte* Name = Utf8.Alloc("RiffRind");
    public static readonly byte* Vendor = Utf8.Alloc("CheeseSolutions");
    public static readonly byte* Url = Utf8.Alloc("https://github.com/CheeseSolutions/RiffRind");
    /// <summary>The app's version (the build stamps it on every assembly), as major.minor.patch.</summary>
    public static readonly byte* Version = Utf8.Alloc((typeof(HostStrings).Assembly.GetName().Version ?? new Version(0, 0, 0)).ToString(3));
}
