using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Where Player's fields are in <c>settings/player.json</c>, as a profile's overrides name them
/// (<see cref="PlayerOverrides"/>): what each of Player's rows marks and reverts. A section's place covers
/// every field in it.
/// </summary>
public static class PlayerField
{
    /// <summary>Company Name.</summary>
    public const string Company = "company";

    /// <summary>Product Name.</summary>
    public const string Product = "product";

    /// <summary>Version.</summary>
    public const string Version = "version";

    /// <summary>Default Icon.</summary>
    public const string Icon = "icon";

    /// <summary>Windows' File Description.</summary>
    public const string Description = "description";

    /// <summary>Copyright.</summary>
    public const string Copyright = "copyright";

    /// <summary>Identifier.</summary>
    public const string Identifier = "identifier";

    /// <summary>Third-Party Notices.</summary>
    public const string ThirdPartyNotices = "thirdPartyNotices";

    /// <summary>Optimize For.</summary>
    public const string Optimize = "optimize";

    /// <summary>Culture Data.</summary>
    public const string CultureData = "cultureData";

    /// <summary>Glass Shows.</summary>
    public const string GlassShowsInterface = "glassShowsInterface";

    /// <summary>The web's Web Page.</summary>
    public const string WebPage = "web.page";

    /// <summary>The web page's Background Color.</summary>
    public const string WebBackground = "web.background";

    /// <summary>The web page's Accent Color.</summary>
    public const string WebAccent = "web.accent";

    /// <summary>The web page's Engine Badge.</summary>
    public const string WebBadge = "web.badge";

    /// <summary>Fullscreen Mode.</summary>
    public const string Fullscreen = "window.fullscreen";

    /// <summary>The Default Window Size's width.</summary>
    public const string Width = "window.width";

    /// <summary>The Default Window Size's height.</summary>
    public const string Height = "window.height";

    /// <summary>Resizable Window.</summary>
    public const string Resizable = "window.resizable";

    /// <summary>Override for Windows.</summary>
    public const string OverrideWindowsIcons = "windows.overrideIcons";

    /// <summary>The images of Windows' icon sizes, each size's a field in it.</summary>
    public const string WindowsIcons = "windows.icons";

    /// <summary>macOS's Bundle Identifier.</summary>
    public const string MacBundleIdentifier = "mac.bundleIdentifier";

    /// <summary>Android's Package Name.</summary>
    public const string AndroidPackage = "android.package";

    /// <summary>Android's Version Code.</summary>
    public const string AndroidVersionCode = "android.versionCode";

    /// <summary>Android's Orientation.</summary>
    public const string AndroidOrientation = "android.orientation";

    /// <summary>Android's Hide System Bars.</summary>
    public const string AndroidFullscreen = "android.fullscreen";

    /// <summary>Android's Anti-Aliasing.</summary>
    public const string AndroidMsaa = "android.msaa";

    /// <summary>Android's Target Architectures.</summary>
    public const string AndroidX64 = "android.x64";

    /// <summary>iOS's Bundle Identifier.</summary>
    public const string IOSBundleIdentifier = "ios.bundleIdentifier";

    /// <summary>iOS's Orientation.</summary>
    public const string IOSOrientation = "ios.orientation";

    /// <summary>iOS's Hide Status Bar.</summary>
    public const string IOSStatusBarHidden = "ios.statusBarHidden";

    /// <summary>iOS's Build Number.</summary>
    public const string IOSBuildNumber = "ios.buildNumber";

    /// <summary>A platform's icon layer: <c>android.icon.foreground</c>.</summary>
    public static string IconLayer(LayeredPlatform platform, IconLayer layer) => $"{SectionOf(platform)}.icon.{layer switch
    {
        ViewModels.IconLayer.Background => "background",
        ViewModels.IconLayer.Foreground => "foreground",
        _ => "monochrome",
    }}";

    /// <summary>A platform's icon background's color, which stands in place of its background's image.</summary>
    public static string IconBackgroundColor(LayeredPlatform platform) => $"{SectionOf(platform)}.icon.backgroundColor";

    /// <summary>A platform's section in <c>player.json</c>.</summary>
    private static string SectionOf(LayeredPlatform platform) => platform switch
    {
        LayeredPlatform.Mac => "mac",
        LayeredPlatform.Android => "android",
        _ => "ios",
    };
}
