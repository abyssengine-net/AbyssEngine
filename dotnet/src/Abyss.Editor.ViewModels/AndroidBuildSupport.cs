using System.Globalization;
using System.IO.Compression;
using System.Reflection;

namespace Abyss.Editor.ViewModels;

/// <summary>Where the tools an Android build is made with are on this computer: what <c>dotnet/build/Abyss.Android.targets</c> is given.</summary>
/// <param name="Sdk">Google's Android SDK: its platforms, its build tools and adb.</param>
/// <param name="Ndk">The Android NDK, whose compilers and linker link the game for Android.</param>
/// <param name="JavaHome">A Java of <see cref="AndroidBuildSupport.OldestJava"/> or newer, which Gradle runs on.</param>
/// <param name="Gradle">Gradle's command, which makes the APK.</param>
public sealed record AndroidTools(string Sdk, string Ndk, string JavaHome, string Gradle)
{
    /// <summary>The NDK's compilers and linker, which NativeAOT looks up on the PATH.</summary>
    public string NdkBin => Path.Combine(Ndk, "toolchains", "llvm", "prebuilt", AndroidBuildSupport.NdkHost, "bin");

    /// <summary>adb, which installs a game on a phone, starts it and reads what it logs.</summary>
    public string Adb => Path.Combine(Sdk, "platform-tools", OperatingSystem.IsWindows() ? "adb.exe" : "adb");
}

/// <summary>
/// What building a game for Android needs beyond a desktop's tools: Google's Android SDK and NDK and a
/// Java, found where Android Studio or another installer put them, or installed by Install Android
/// Build Support where they are not; and Gradle, at the version the engine's Android project is
/// written for, and Rust's Android targets, which it always downloads and adds.
/// </summary>
/// <remarks>
/// <para>
/// <b>The SDK</b> where <c>ANDROID_HOME</c> or <c>ANDROID_SDK_ROOT</c> says, or where Android Studio
/// and Visual Studio install it. <b>The NDK</b> where <c>ANDROID_NDK_HOME</c> says, or the newest of
/// <see cref="OldestNdk"/> or later in the SDK's <c>ndk</c> folder, as Android Studio's SDK Manager puts
/// it. <b>Java</b> where <c>JAVA_HOME</c> says, or Android Studio's own, or the newest installed of
/// <see cref="OldestJava"/> or later.
/// </para>
/// <para>
/// <b>Gradle</b> is the release's own archive, checked against the SHA-256 it was released with and
/// unpacked into <see cref="Folder"/>; its folder there is Gradle installed. So are Java, Eclipse
/// Temurin's, and the SDK, its command-line tools as Google released them (checked against the SHA-1
/// its list gives) whose <c>sdkmanager</c> installs the rest, where they are not found: no
/// administrator is asked, and an installer's own SDK is never written to.
/// </para>
/// </remarks>
public static partial class AndroidBuildSupport
{
    /// <summary>Gradle's version: the one the engine's Android project and its Android Gradle plugin are written for.</summary>
    public const string GradleVersion = "9.9.1";

    /// <summary>The SHA-256 of Gradle's archive, as released.</summary>
    public const string GradleSha256 = "d8a18a7a841dd5df825d35a685fad6f2d7f12ac0c280e57b67c27b4a520ba228";

    /// <summary>How many bytes Gradle's archive is.</summary>
    public const long GradleSize = 134921139;

    /// <summary>The oldest NDK the engine links with: the first whose Clang Rust's Android target is built for.</summary>
    public const int OldestNdk = 27;

    /// <summary>The oldest Java Gradle and the Android Gradle plugin run on.</summary>
    public const int OldestJava = 17;

    /// <summary>The Rust target the engine is built for on Android, which rustup adds.</summary>
    public const string RustTarget = "aarch64-linux-android";

    /// <summary>The Rust target the engine is built for on Android on x86-64, where Player asks for it, which rustup adds too.</summary>
    public const string RustTargetX64 = "x86_64-linux-android";

    /// <summary>
    /// The OpenSSL a game built for Android carries, which the SDK brings built
    /// (tools/android-openssl/build.sh, its OPENSSL_VERSION), for its notices.
    /// </summary>
    public const string OpenSslVersion = "3.5.9";

    /// <summary>Both of Android's Rust targets, which Install Android Build Support adds.</summary>
    public static IReadOnlyList<string> RustTargets { get; } = [RustTarget, RustTargetX64];

    private static readonly HttpClient s_downloads = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Gradle's archive, from Gradle's own releases.</summary>
    public static Uri GradleDownload { get; } = new($"https://services.gradle.org/distributions/gradle-{GradleVersion}-bin.zip");

    /// <summary>Where Gradle is installed: with the editor's other files for this user.</summary>
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "AndroidBuildSupport");

    /// <summary>Gradle's command, once installed.</summary>
    public static string Gradle => GradleIn(Folder);

    /// <summary>What the NDK calls this computer's system, its tools' folder under <c>toolchains/llvm/prebuilt</c>.</summary>
    public static string NdkHost { get; } = OperatingSystem.IsWindows() ? "windows-x86_64" : OperatingSystem.IsMacOS() ? "darwin-x86_64" : "linux-x86_64";

    /// <summary>Whether everything Install Android Build Support would install is here.</summary>
    public static bool Installed => Plan().Nothing;

    /// <summary>
    /// Where every tool is, or null with what is missing said in <paramref name="missing"/>, each as a
    /// sentence's end says it: <c>the Android NDK 27 or newer, which Android Studio's SDK Manager installs</c>.
    /// </summary>
    public static AndroidTools? Find(out IReadOnlyList<string> missing) => Find(Environment.GetEnvironmentVariable, Folder, RustHome(), out missing);

    /// <summary>
    /// Where every tool is, the environment's variables read from <paramref name="variable"/>, Gradle
    /// in <paramref name="folder"/> and rustup's toolchains in <paramref name="rustup"/>; see <see cref="Find(out IReadOnlyList{string})"/>.
    /// </summary>
    internal static AndroidTools? Find(Func<string, string?> variable, string folder, string rustup, out IReadOnlyList<string> missing)
    {
        ArgumentNullException.ThrowIfNull(variable);

        string? sdk = FindSdk(variable, SdkPlacesWith(folder));
        string? ndk = FindNdk(variable, sdk);
        string? java = FindJava(variable, JavaPlacesWith(folder));
        string gradle = GradleIn(folder);

        var lacking = new List<string>();
        if (sdk is null)
        {
            lacking.Add("the Android SDK, which Install Android Build Support installs");
        }

        if (ndk is null)
        {
            lacking.Add($"the Android NDK {OldestNdk} or newer, which Install Android Build Support installs");
        }

        if (java is null)
        {
            lacking.Add($"Java {OldestJava} or newer, which Install Android Build Support installs");
        }

        if (!File.Exists(gradle))
        {
            lacking.Add($"Gradle {GradleVersion}, which Install Android Build Support downloads");
        }

        foreach (string target in RustTargets.Where(target => !RustTargetAdded(rustup, target)))
        {
            lacking.Add($"Rust's {target} target, which Install Android Build Support adds");
        }

        missing = lacking;
        return lacking.Count == 0 ? new AndroidTools(sdk!, ndk!, java!, gradle) : null;
    }

    /// <summary>The SDK: where <c>ANDROID_HOME</c> or <c>ANDROID_SDK_ROOT</c> says, or the first of <paramref name="places"/> that is one.</summary>
    internal static string? FindSdk(Func<string, string?> variable, IEnumerable<string> places) =>
        new[] { variable("ANDROID_HOME"), variable("ANDROID_SDK_ROOT") }
            .OfType<string>()
            .Concat(places)
            .FirstOrDefault(IsSdk);

    /// <summary>
    /// The NDK: where <c>ANDROID_NDK_HOME</c> or <c>ANDROID_NDK_ROOT</c> says, if it is one of
    /// <see cref="OldestNdk"/> or newer; or the newest such in the SDK's <c>ndk</c> folder, or its
    /// <c>ndk-bundle</c>.
    /// </summary>
    internal static string? FindNdk(Func<string, string?> variable, string? sdk)
    {
        foreach (string? named in (string?[])[variable("ANDROID_NDK_HOME"), variable("ANDROID_NDK_ROOT")])
        {
            if (named is { Length: > 0 } && NdkVersion(named) is { } version && version.Major >= OldestNdk)
            {
                return named;
            }
        }

        if (sdk is null)
        {
            return null;
        }

        string side = Path.Combine(sdk, "ndk");
        IEnumerable<string> ndks = Directory.Exists(side) ? Directory.GetDirectories(side) : [];
        return ndks.Append(Path.Combine(sdk, "ndk-bundle"))
            .Select(ndk => (Ndk: ndk, Version: NdkVersion(ndk)))
            .Where(each => each.Version is { } version && version.Major >= OldestNdk)
            .OrderByDescending(each => each.Version)
            .Select(each => each.Ndk)
            .FirstOrDefault();
    }

    /// <summary>
    /// Java: where <c>JAVA_HOME</c> says, if it is <see cref="OldestJava"/> or newer; or the first of
    /// <paramref name="places"/> that is, a place ending <c>*</c> standing for every folder in the folder
    /// before it, the newest of them first.
    /// </summary>
    internal static string? FindJava(Func<string, string?> variable, IEnumerable<string> places)
    {
        ArgumentNullException.ThrowIfNull(variable);
        ArgumentNullException.ThrowIfNull(places);

        if (variable("JAVA_HOME") is { Length: > 0 } home && JavaVersion(home) >= OldestJava)
        {
            return home;
        }

        foreach (string place in places)
        {
            IEnumerable<string> homes = [place];
            if (Path.GetFileName(place) == "*")
            {
                string parent = Path.GetDirectoryName(place)!;
                homes = Directory.Exists(parent) ? Directory.GetDirectories(parent) : [];
            }

            // A Mac's Java keeps its home in Contents/Home.
            homes = homes.Select(each => Directory.Exists(Path.Combine(each, "Contents", "Home")) ? Path.Combine(each, "Contents", "Home") : each);
            if (homes.Select(each => (Home: each, Version: JavaVersion(each)))
                    .Where(each => each.Version >= OldestJava)
                    .OrderByDescending(each => each.Version)
                    .Select(each => each.Home)
                    .FirstOrDefault() is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Whether a folder is an Android SDK: it has its platform tools, its platforms or its build tools.</summary>
    internal static bool IsSdk(string folder) =>
        folder.Length > 0 && (Directory.Exists(Path.Combine(folder, "platform-tools")) || Directory.Exists(Path.Combine(folder, "platforms")) || Directory.Exists(Path.Combine(folder, "build-tools")));

    /// <summary>An NDK's version, as its <c>source.properties</c> says (<c>Pkg.Revision = 28.2.13676358</c>), where it has tools for this computer; null for none.</summary>
    internal static Version? NdkVersion(string ndk)
    {
        string properties = Path.Combine(ndk, "source.properties");
        if (!File.Exists(properties) || !Directory.Exists(Path.Combine(ndk, "toolchains", "llvm", "prebuilt", NdkHost, "bin")))
        {
            return null;
        }

        try
        {
            foreach (string line in File.ReadLines(properties))
            {
                string[] parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
                if (parts.Length == 2 && parts[0] == "Pkg.Revision" && Version.TryParse(parts[1].Split('-')[0], out Version? version))
                {
                    return version;
                }
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // Not an NDK this build can use.
        }

        return null;
    }

    /// <summary>
    /// A Java's major version, as its <c>release</c> file says (<c>JAVA_VERSION="21.0.13"</c>, or
    /// <c>"1.8.0_402"</c> for 8), where it has <c>bin/java</c>; 0 for none.
    /// </summary>
    internal static int JavaVersion(string home)
    {
        string release = Path.Combine(home, "release");
        if (!File.Exists(release) || !File.Exists(Path.Combine(home, "bin", OperatingSystem.IsWindows() ? "java.exe" : "java")))
        {
            return 0;
        }

        try
        {
            foreach (string line in File.ReadLines(release))
            {
                if (!line.StartsWith("JAVA_VERSION=", StringComparison.Ordinal))
                {
                    continue;
                }

                string[] parts = line["JAVA_VERSION=".Length..].Trim('"').Split('.', '_', '+', '-');
                int major = int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int first) ? first : 0;
                return major == 1 && parts.Length > 1 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int second) ? second : major;
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // Not a Java this build can use.
        }

        return 0;
    }

    /// <summary>Gradle's command in a folder Install puts it in.</summary>
    internal static string GradleIn(string folder) => Path.Combine(folder, $"gradle-{GradleVersion}", "bin", OperatingSystem.IsWindows() ? "gradle.bat" : "gradle");

    /// <summary>
    /// Downloads Gradle's archive from <paramref name="from"/> into <paramref name="folder"/> with
    /// <paramref name="http"/>, checked and unpacked, then does <paramref name="afterwards"/>: rustup
    /// adding the targets. See <see cref="Install(bool, IProgress{WebBuildSupportProgress}?, CancellationToken)"/>.
    /// </summary>
    internal static async Task Install(HttpClient http, string folder, Uri from, string sha256, long size, Func<CancellationToken, Task> afterwards, IProgress<WebBuildSupportProgress>? progress, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(afterwards);

        string installed = Path.Combine(folder, $"gradle-{GradleVersion}");
        if (!Directory.Exists(installed))
        {
            Directory.CreateDirectory(folder);
            string archive = installed + ".zip.part";
            string unpacking = installed + ".unpacking";
            try
            {
                await WebBuildSupport.Download(http, "Gradle", from, sha256, archive, got => progress?.Report(new WebBuildSupportProgress(
                    $"Downloading Gradle · {got / 1048576} of {size / 1048576} MB", got / (float)Math.Max(1, size))), stop).ConfigureAwait(false);

                progress?.Report(new WebBuildSupportProgress("Unpacking Gradle", 1f));
                if (Directory.Exists(unpacking))
                {
                    Directory.Delete(unpacking, recursive: true);
                }

                await ZipFile.ExtractToDirectoryAsync(archive, unpacking, overwriteFiles: false, stop).ConfigureAwait(false);

                // The archive's one folder, put in place whole: a folder there is Gradle installed.
                string[] folders = Directory.GetDirectories(unpacking);
                Directory.Move(folders.Length == 1 && Directory.GetFiles(unpacking).Length == 0 ? folders[0] : unpacking, installed);
            }
            finally
            {
                File.Delete(archive);
                if (Directory.Exists(unpacking))
                {
                    Directory.Delete(unpacking, recursive: true);
                }
            }
        }

        progress?.Report(new WebBuildSupportProgress("Adding Rust's Android targets", 1f));
        await afterwards(stop).ConfigureAwait(false);
    }

    /// <summary>Where rustup keeps its toolchains: <c>RUSTUP_HOME</c>, or <c>.rustup</c> in the user's folder.</summary>
    internal static string RustHome() => Environment.GetEnvironmentVariable("RUSTUP_HOME") is { Length: > 0 } set
        ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rustup");

    /// <summary>
    /// The toolchain a game's Rust is built with, the engine's channel: what the build names beside
    /// every workspace it writes, and what Rust's targets are added to, stable.
    /// </summary>
    internal static string RustToolchain { get; } = typeof(AndroidBuildSupport).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(said => said.Key == "RustToolchain")?.Value is { Length: > 0 } channel ? channel : "stable";

    /// <summary>
    /// Whether the toolchain a game's Rust is built with, <see cref="RustToolchain"/>'s, which rustup
    /// keeps by its channel and the machine's triple, or by its name alone where it was linked, has
    /// <paramref name="target"/>'s standard library; another toolchain's is not the one a build uses.
    /// </summary>
    internal static bool RustTargetAdded(string rustup, string target)
    {
        string toolchains = Path.Combine(rustup, "toolchains");
        return Directory.Exists(toolchains) && Directory.GetDirectories(toolchains)
            .Where(toolchain => Path.GetFileName(toolchain) is { } name && (name == RustToolchain || name.StartsWith(RustToolchain + "-", StringComparison.Ordinal)))
            .Any(toolchain => Directory.Exists(Path.Combine(toolchain, "lib", "rustlib", target)));
    }

    /// <summary>Where Android Studio and Visual Studio install the SDK on this system.</summary>
    private static IEnumerable<string> SdkPlaces()
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Android", "android-sdk");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Android", "android-sdk");
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return Path.Combine(user, "Library", "Android", "sdk");
        }
        else
        {
            yield return Path.Combine(user, "Android", "Sdk");
        }
    }

    /// <summary>Where Android Studio carries its Java, and where Javas are installed, on this system; see <see cref="FindJava"/>.</summary>
    private static IEnumerable<string> JavaPlaces()
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            yield return Path.Combine(programs, "Android", "Android Studio", "jbr");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Android Studio", "jbr");
            foreach (string vendor in (string[])["Microsoft", "Eclipse Adoptium", "Amazon Corretto", "Java", "Zulu", "BellSoft", "Semeru"])
            {
                yield return Path.Combine(programs, vendor, "*");
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return "/Applications/Android Studio.app/Contents/jbr/Contents/Home";
            yield return Path.Combine(user, "Applications", "Android Studio.app", "Contents", "jbr", "Contents", "Home");
            foreach (string jdk in Directory.Exists("/Library/Java/JavaVirtualMachines") ? Directory.GetDirectories("/Library/Java/JavaVirtualMachines") : [])
            {
                yield return Path.Combine(jdk, "Contents", "Home");
            }
        }
        else
        {
            yield return "/opt/android-studio/jbr";
            yield return Path.Combine(user, "android-studio", "jbr");
            yield return "/snap/android-studio/current/jbr";
            yield return "/usr/lib/jvm/*";
        }
    }
}
