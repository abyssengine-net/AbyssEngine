using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A platform a game is built for: its name, its folder in a game's <c>builds</c>, the .NET runtime
/// and Rust target its executable is compiled for, and what the executable is: a file
/// (<c>Orbit.exe</c> or <c>Orbit</c>) or, on a Mac, an app (<c>Orbit.app</c>).
/// </summary>
/// <remarks>
/// <para>
/// An editor builds desktop games only for its own platform (<see cref="Host"/>): NativeAOT compiles
/// a game's C# for the system it runs on, and a Mac's SDK and signing tools run only on a Mac. So a
/// Linux game is built in an editor on Linux, and a macOS game in one on a Mac.
/// </para>
/// <para>
/// It also builds for the web (<see cref="Web"/>) on Windows and Linux: a page any browser plays,
/// the C# compiled to WebAssembly by .NET's experimental NativeAOT, which runs on those two. For
/// Android (<see cref="Android"/>) on all three: an APK, the C# compiled by NativeAOT for Android
/// and linked with the NDK, which every desktop has (<see cref="AndroidBuildSupport"/>).
/// For iOS (<see cref="IOS"/>) on a Mac: an app for an iPhone or iPad or for the Simulator
/// (<see cref="IOSChoice"/>), built with Xcode's SDK and tools (<see cref="IOSBuildSupport"/>).
/// </para>
/// </remarks>
public sealed class GamePlatform
{
    private GamePlatform(string name, string folder, string runtime, string target, string architecture, string where, string? natives = null)
    {
        Name = name;
        Folder = folder;
        Runtime = runtime;
        Target = target;
        Architecture = architecture;
        Where = where;
        Natives = natives ?? runtime;
    }

    /// <summary>Windows, 64-bit: <c>builds/win64/Orbit.exe</c>.</summary>
    public static GamePlatform Windows { get; } = new("Windows", "win64", "win-x64", "x86_64-pc-windows-msvc", "x64", "Windows");

    /// <summary>Linux, 64-bit: <c>builds/linux64/Orbit</c>.</summary>
    public static GamePlatform Linux { get; } = new("Linux", "linux64", "linux-x64", "x86_64-unknown-linux-gnu", "x64", "Linux");

    /// <summary>macOS on Apple Silicon: <c>builds/macos/Orbit.app</c>.</summary>
    public static GamePlatform Mac { get; } = new("macOS", "macos", "osx-arm64", "aarch64-apple-darwin", "Apple Silicon", "a Mac");

    /// <summary>The web, a page a browser plays: <c>builds/web/index.html</c>.</summary>
    public static GamePlatform Web { get; } = new("Web", "web", "wasi-wasm", "wasm32-unknown-unknown", "WebAssembly", "Windows or Linux");

    /// <summary>
    /// Android phones and tablets on 64-bit ARM: <c>builds/android/Orbit.apk</c>. Its packages' native
    /// libraries are those built for Android's C library, <c>linux-bionic-arm64</c>, which .NET's
    /// runtimes take for Android's.
    /// </summary>
    public static GamePlatform Android { get; } = new("Android", "android", "android-arm64", "aarch64-linux-android", "ARM64", "Windows, Linux or a Mac", "linux-bionic-arm64");

    /// <summary>
    /// iPhones and iPads: <c>builds/ios/Orbit.app</c>. Its runtime and Rust target are a device's;
    /// a build for the Simulator takes the Simulator's (<see cref="IOSChoice"/>).
    /// </summary>
    public static GamePlatform IOS { get; } = new("iOS", "ios", "ios-arm64", "aarch64-apple-ios", "ARM64", "a Mac");

    /// <summary>The desktop platforms, in the order Build Settings lists them.</summary>
    public static IReadOnlyList<GamePlatform> Desktop { get; } = [Windows, Linux, Mac];

    /// <summary>Every platform: the desktops, then Android and iOS, then the web.</summary>
    public static IReadOnlyList<GamePlatform> All { get; } = [Windows, Linux, Mac, Android, IOS, Web];

    /// <summary>The platform this editor runs on, the one it builds for.</summary>
    public static GamePlatform Host { get; } = OperatingSystem.IsMacOS() ? Mac : OperatingSystem.IsLinux() ? Linux : Windows;

    /// <summary>What it is called: <c>Windows</c>, <c>Linux</c>, <c>macOS</c>.</summary>
    public string Name { get; }

    /// <summary>The folder in a game's <c>builds</c> its builds go in: <c>win64</c>, <c>linux64</c>, <c>macos</c>.</summary>
    public string Folder { get; }

    /// <summary>The .NET runtime its executable is compiled for: <c>win-x64</c>, <c>linux-x64</c>, <c>osx-arm64</c>.</summary>
    public string Runtime { get; }

    /// <summary>The folder in a package's <c>native</c> folder its libraries for it are in: its runtime's, but Android's <c>linux-bionic-arm64</c>.</summary>
    public string Natives { get; }

    /// <summary>The Rust target its executable is compiled for: <c>x86_64-pc-windows-msvc</c> and the others.</summary>
    public string Target { get; }

    /// <summary>The processors it runs on, as Build Settings says them: <c>x64</c>, <c>Apple Silicon</c>.</summary>
    public string Architecture { get; }

    /// <summary>Where an editor building for it runs, as a sentence says it: <c>Linux</c>, <c>a Mac</c>.</summary>
    public string Where { get; }

    /// <summary>Whether a game built for it is an app, a folder its system shows as one thing: a Mac's.</summary>
    public bool Bundled => this == Mac;

    /// <summary>Whether a game built for it is played in a browser.</summary>
    public bool InBrowser => this == Web;

    /// <summary>
    /// Whether a game built for it is installed on a device of its own, a phone or a tablet, rather
    /// than played where it was built: Android's, and iOS's, the Simulator's included.
    /// </summary>
    public bool OnDevice => this == Android || this == IOS;

    /// <summary>
    /// What a game's shaders are drawn on there: a desktop's GPU, or a phone's; or in a browser WebGPU
    /// where it has it and WebGL2 where it has not, a game for the web built for each and its page
    /// loading the one it can.
    /// </summary>
    public IReadOnlyList<ShaderTarget> Shaders =>
        InBrowser ? [ShaderTarget.WebGl2, ShaderTarget.WebGpu] : OnDevice ? [ShaderTarget.Mobile] : [ShaderTarget.Native];

    /// <summary>
    /// Which tab of a texture's Inspector says how it is imported for it: Android's, whose GPUs take
    /// ASTC; iOS's, as iPhones' do, and the Simulator, which takes no BC; the web's; or, for Windows,
    /// Linux and macOS alike, Desktop's.
    /// </summary>
    public TexturePlatform Textures => this == IOS ? TexturePlatform.IOS : OnDevice ? TexturePlatform.Android : InBrowser ? TexturePlatform.Web : TexturePlatform.Desktop;

    /// <summary>Whether this editor builds for it: the platform the editor runs on, the web from Windows or Linux, Android from any, and iOS from a Mac.</summary>
    public bool Builds => this == Host || (InBrowser && Host != Mac) || this == Android || (this == IOS && Host == Mac);

    /// <summary>Why this editor does not build for it - <c>Building for macOS needs the editor running on a Mac</c> - or null where it does.</summary>
    public string? WhyNot => Builds ? null : $"Building for {Name} needs the editor running on {Where}";

    /// <summary>What a game built for it into <paramref name="folder"/> as <paramref name="name"/> is: its executable, or its app.</summary>
    /// <param name="folder">Where it was built.</param>
    /// <param name="name">What it is called, without an extension.</param>
    public string Built(string folder, string name) => Path.Combine(
        folder,
        InBrowser ? "index.html" : Bundled || this == IOS ? name + MacBundle.Extension : this == Android ? name + ".apk" : this == Windows ? name + ".exe" : name);

    /// <summary>The platform named <paramref name="name"/>, by what it is called or by its folder - <c>Web</c>, <c>web</c>, <c>win64</c> - or null for none.</summary>
    /// <param name="name">What it is called, or its folder.</param>
    public static GamePlatform? Named(string name) => All.FirstOrDefault(platform =>
        string.Equals(platform.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(platform.Folder, name, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc/>
    public override string ToString() => Name;
}
