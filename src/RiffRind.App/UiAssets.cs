using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App;

/// <summary>The pictures the UI layer draws with, loaded from the files next to the app into a window's textures.</summary>
internal static class UiAssets
{
    /// <summary>Loads the icon atlas into <paramref name="ui"/>. Without the file the UI draws no icons, and says so once.</summary>
    public static void Load(Renderer renderer, Gui ui)
    {
        var path = IconAtlas.DefaultPath;
        if (File.Exists(path) && Picture.DecodeMask(File.ReadAllBytes(path)) is { } atlas) ui.Icons = renderer.CreateTexture(atlas);
        else Console.Error.WriteLine($"No icons: {path} is missing or unreadable.");
        if (Logo() is { } logo) ui.Logo = renderer.CreateTexture(logo);
    }

    /// <summary>The app's logo as a picture (the banner's, the window's icon), or null without its file.</summary>
    public static Picture? Logo() => File.Exists(IconAtlas.LogoPath) ? Picture.Decode(File.ReadAllBytes(IconAtlas.LogoPath)) : null;

    /// <summary>Before the window goes away.</summary>
    public static void Release(Renderer renderer, Gui ui)
    {
        renderer.Delete(ui.Icons);
        ui.Icons = default;
        renderer.Delete(ui.Logo);
        ui.Logo = default;
    }
}
