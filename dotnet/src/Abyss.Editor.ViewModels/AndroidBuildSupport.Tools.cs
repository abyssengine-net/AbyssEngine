using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Abyss.Editor.ViewModels;

/// <summary>A tool's archive as its publisher released it: where it is, its hash and how many bytes.</summary>
/// <param name="Url">Where it is downloaded from.</param>
/// <param name="Hash">Its hash, hexadecimal: SHA-256, or SHA-1 where its publisher gives only that.</param>
/// <param name="Size">How many bytes it is.</param>
/// <param name="Sha1">Whether <paramref name="Hash"/> is a SHA-1, as Google gives its SDK's.</param>
public sealed record ToolArchive(Uri Url, string Hash, long Size, bool Sha1 = false);

/// <summary>What Install Android Build Support installs on this computer, of what it finds missing.</summary>
/// <param name="Java">A Java, Eclipse Temurin's, where none of <see cref="AndroidBuildSupport.OldestJava"/> or newer is found.</param>
/// <param name="Sdk">An Android SDK of the editor's own, with its NDK, where no SDK with an NDK new enough is found.</param>
/// <param name="Gradle">Gradle, which is always the editor's own.</param>
/// <param name="RustTargets">Rust's Android targets not added yet.</param>
public sealed record AndroidInstallPlan(bool Java, bool Sdk, bool Gradle, IReadOnlyList<string> RustTargets)
{
    /// <summary>Whether everything is here already.</summary>
    public bool Nothing => !Java && !Sdk && !Gradle && RustTargets.Count == 0;

    /// <summary>Whether Google's SDK license is to be accepted first: whenever the SDK is installed.</summary>
    public bool NeedsLicense => Sdk;

    /// <summary>What it installs, as a sentence's end says it: <c>Java 21, the Android SDK and NDK, Gradle 9.9.1 and Rust's Android targets</c>.</summary>
    public string Says
    {
        get
        {
            List<string> parts = [];
            if (Java)
            {
                parts.Add($"Java {AndroidBuildSupport.JavaRelease.Split('.')[0]}");
            }

            if (Sdk)
            {
                parts.Add("the Android SDK and NDK");
            }

            if (Gradle)
            {
                parts.Add($"Gradle {AndroidBuildSupport.GradleVersion}");
            }

            if (RustTargets.Count > 0)
            {
                parts.Add(RustTargets.Count == 1 ? $"Rust's {RustTargets[0]} target" : "Rust's Android targets");
            }

            return parts.Count <= 1 ? string.Concat(parts) : $"{string.Join(", ", parts[..^1])} and {parts[^1]}";
        }
    }
}

public static partial class AndroidBuildSupport
{
    /// <summary>The Java Install Android Build Support installs where none is found: Eclipse Temurin's, a long-term support release Gradle runs on.</summary>
    public const string JavaRelease = "21.0.13+9";

    /// <summary>The build of Google's SDK command-line tools it starts the SDK with, whose <c>sdkmanager</c> installs the rest.</summary>
    public const string CommandLineToolsBuild = "16111833";

    /// <summary>The NDK it installs: r28c, the version a game's native libraries are built with.</summary>
    public const string NdkRelease = "28.2.13676358";

    /// <summary>The license of Google's SDK, which <c>sdkmanager</c> asks to be accepted and the person installing reads first.</summary>
    public const string SdkLicense = "android-sdk-license";

    /// <summary>
    /// What <c>sdkmanager</c> installs into the editor's own SDK: adb, the platform and build tools
    /// the app's Gradle project compiles with (its Android Gradle plugin's own build tools), and the NDK.
    /// </summary>
    public static IReadOnlyList<string> SdkPackages { get; } = ["platform-tools", "platforms;android-36", "build-tools;36.0.0", $"ndk;{NdkRelease}"];

    /// <summary>Google's list of its SDK's packages, which holds its license's text.</summary>
    public static Uri SdkRepository { get; } = new("https://dl.google.com/android/repository/repository2-3.xml");

    /// <summary>Temurin's archive for this computer, as Adoptium released it; null where it releases none for it.</summary>
    public static ToolArchive? JavaDownload { get; } = OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture == Architecture.X64
        ? Temurin("x64_windows", "zip", "a4dbaa05fca4bd89d84584e58c459bd732efebb1722af80ab13c6516832004f9", 205421281)
        : OperatingSystem.IsLinux() && RuntimeInformation.OSArchitecture == Architecture.X64
            ? Temurin("x64_linux", "tar.gz", "d7f5d5cf865a2902b70ff549b97586a7d3f234e016f041ab447ea740c7d66d1c", 207858352)
            : OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture == Architecture.Arm64
                ? Temurin("aarch64_mac", "tar.gz", "bf036b35b071bfb2f54f2c0af8ee8d88afa95ee6eb3dce02c0f94cfc2524d04a", 199754598)
                : null;

    /// <summary>Google's SDK command-line tools for this computer, as its list of packages gives them.</summary>
    public static ToolArchive? CommandLineToolsDownload { get; } = OperatingSystem.IsWindows()
        ? Tools("win", "57d04f2d75eb8e8fffc5000a987e5de4b5a63e9d", 154957218)
        : OperatingSystem.IsLinux()
            ? Tools("linux", "e025545c62a8e64c7559119566a569fb1dec5f60", 181052239)
            : OperatingSystem.IsMacOS()
                ? RuntimeInformation.OSArchitecture == Architecture.Arm64
                    ? Tools("mac_arm64", "ad03dc49bfacfd52c110b14104ea548b8a07e830", 155384151)
                    : Tools("mac_x86_64", "112cf9618794a997ff273537d55bee02c22abffe", 155582504)
                : null;

    /// <summary>The SDK Install Android Build Support makes, where none is found.</summary>
    public static string OwnSdk => Path.Combine(Folder, "sdk");

    /// <summary>What Install Android Build Support would install on this computer now.</summary>
    public static AndroidInstallPlan Plan() => Plan(Environment.GetEnvironmentVariable, Folder, RustHome());

    /// <summary>What it would install, the environment read from <paramref name="variable"/>, its own tools in <paramref name="folder"/> and rustup's toolchains in <paramref name="rustup"/>.</summary>
    internal static AndroidInstallPlan Plan(Func<string, string?> variable, string folder, string rustup)
    {
        string? sdk = FindSdk(variable, SdkPlacesWith(folder));
        return new AndroidInstallPlan(
            FindJava(variable, JavaPlacesWith(folder)) is null,
            sdk is null || FindNdk(variable, sdk) is null,
            !File.Exists(GradleIn(folder)),
            [.. RustTargets.Where(target => !RustTargetAdded(rustup, target))]);
    }

    /// <summary>
    /// Installs what <see cref="Plan()"/> finds missing, once for this computer: Java, the SDK with
    /// its NDK — only once its license has been accepted — Gradle, and Rust's Android targets; saying
    /// how far it has come as it goes.
    /// </summary>
    /// <param name="licenseAccepted">Whether the person installing read and accepted Google's SDK license.</param>
    /// <param name="progress">Told how far it has come.</param>
    /// <param name="stop">Stops it; what was half done is gone.</param>
    /// <exception cref="HttpRequestException">A download could not be made.</exception>
    /// <exception cref="InvalidDataException">A download was not the archive released.</exception>
    /// <exception cref="IOException">A tool could not be installed, or the SDK's license was not accepted.</exception>
    public static async Task Install(bool licenseAccepted, IProgress<WebBuildSupportProgress>? progress, CancellationToken stop)
    {
        AndroidInstallPlan plan = Plan();
        if (plan.Java)
        {
            ToolArchive java = JavaDownload ?? throw new IOException($"Java {OldestJava} or newer is needed, and the editor has none to install on this computer: install one, and say where in JAVA_HOME.");
            await InstallJava(s_downloads, Folder, java, progress, stop).ConfigureAwait(false);
        }

        if (plan.Sdk)
        {
            if (!licenseAccepted)
            {
                throw new IOException("the Android SDK is installed once its license is accepted");
            }

            ToolArchive tools = CommandLineToolsDownload ?? throw new IOException("the editor has no Android SDK to install on this computer: install Android Studio, and say where its SDK is in ANDROID_HOME.");
            string java = FindJava(Environment.GetEnvironmentVariable, JavaPlacesWith(Folder)) ?? throw new IOException($"Java {OldestJava} or newer, which the SDK's tools run on, is not found");
            await InstallCommandLineTools(s_downloads, OwnSdk, tools, progress, stop).ConfigureAwait(false);
            await RunSdkManager(SdkManagerIn(OwnSdk), java, OwnSdk, SdkPackages, licenseAccepted, progress, stop).ConfigureAwait(false);
        }

        await Install(s_downloads, Folder, GradleDownload, GradleSha256, GradleSize, AddRustTargets, progress, stop).ConfigureAwait(false);
    }

    /// <summary>The text of Google's SDK license, as its list of packages holds it, for the person installing to read.</summary>
    /// <exception cref="HttpRequestException">The list could not be read.</exception>
    /// <exception cref="InvalidDataException">The list has no such license.</exception>
    public static Task<string> SdkLicenseText(CancellationToken stop) => SdkLicenseText(s_downloads, SdkRepository, stop);

    /// <summary>The text of Google's SDK license, from the list at <paramref name="from"/>; see <see cref="SdkLicenseText(CancellationToken)"/>.</summary>
    internal static async Task<string> SdkLicenseText(HttpClient http, Uri from, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(http);
        string xml = await http.GetStringAsync(from, stop).ConfigureAwait(false);
        XElement? license = XDocument.Parse(xml).Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "license" && (string?)element.Attribute("id") == SdkLicense);
        return license?.Value.Trim() ?? throw new InvalidDataException($"Google's list of its SDK's packages has no {SdkLicense}");
    }

    /// <summary>
    /// Java downloaded, checked and unpacked into <c>java</c> in <paramref name="folder"/>, under the
    /// release's own folder name, where <see cref="Find(out IReadOnlyList{string})"/> looks.
    /// </summary>
    internal static async Task InstallJava(HttpClient http, string folder, ToolArchive java, IProgress<WebBuildSupportProgress>? progress, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(java);
        string into = Path.Combine(folder, "java");
        Directory.CreateDirectory(into);
        string name = $"Java {JavaRelease.Split('.')[0]}";
        await Unpacked(http, java, name, Path.Combine(into, $"jdk-{JavaRelease}"), progress, stop).ConfigureAwait(false);
    }

    /// <summary>
    /// Google's SDK command-line tools downloaded, checked and unpacked into <paramref name="sdk"/>'s
    /// <c>cmdline-tools/latest</c>, as their <c>sdkmanager</c> expects to be.
    /// </summary>
    internal static async Task InstallCommandLineTools(HttpClient http, string sdk, ToolArchive tools, IProgress<WebBuildSupportProgress>? progress, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(tools);
        string into = Path.Combine(sdk, "cmdline-tools");
        Directory.CreateDirectory(into);
        await Unpacked(http, tools, "the Android SDK's tools", Path.Combine(into, "latest"), progress, stop).ConfigureAwait(false);
    }

    /// <summary>
    /// An archive downloaded, checked and unpacked, its one folder put in place whole at
    /// <paramref name="installed"/>: a folder there is it installed, and one there already is kept.
    /// </summary>
    private static async Task Unpacked(HttpClient http, ToolArchive download, string name, string installed, IProgress<WebBuildSupportProgress>? progress, CancellationToken stop)
    {
        if (Directory.Exists(installed))
        {
            return;
        }

        string archive = installed + ".part";
        string unpacking = installed + ".unpacking";
        try
        {
            await WebBuildSupport.Download(http, name, download.Url, download.Hash, archive, got => progress?.Report(new WebBuildSupportProgress(
                $"Downloading {name} · {got / 1048576} of {download.Size / 1048576} MB", got / (float)Math.Max(1, download.Size))), stop, download.Sha1 ? HashAlgorithmName.SHA1 : HashAlgorithmName.SHA256).ConfigureAwait(false);

            progress?.Report(new WebBuildSupportProgress($"Unpacking {name}", 1f));
            if (Directory.Exists(unpacking))
            {
                Directory.Delete(unpacking, recursive: true);
            }

            Directory.CreateDirectory(unpacking);
            if (download.Url.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                await ZipFile.ExtractToDirectoryAsync(archive, unpacking, overwriteFiles: false, stop).ConfigureAwait(false);
            }
            else
            {
                await using FileStream file = File.OpenRead(archive);
                await using var gzip = new GZipStream(file, CompressionMode.Decompress);
                await TarFile.ExtractToDirectoryAsync(gzip, unpacking, overwriteFiles: false, stop).ConfigureAwait(false);
            }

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

    /// <summary>The SDK's <c>sdkmanager</c>, which the command-line tools carry.</summary>
    internal static string SdkManagerIn(string sdk) =>
        Path.Combine(sdk, "cmdline-tools", "latest", "bin", OperatingSystem.IsWindows() ? "sdkmanager.bat" : "sdkmanager");

    /// <summary>
    /// <paramref name="manager"/> installing <paramref name="packages"/> into <paramref name="sdk"/>
    /// on <paramref name="java"/>, saying how far it has come. Where it asks for a license to be
    /// accepted, Google's SDK license is, once the person installing accepted it, and any other is
    /// not, which stops the install, saying which. Each package's folder is looked for once it ends:
    /// sdkmanager ends well having installed none of a package it does not know.
    /// </summary>
    internal static async Task RunSdkManager(string manager, string java, string sdk, IReadOnlyList<string> packages, bool licenseAccepted, IProgress<WebBuildSupportProgress>? progress, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(packages);
        var start = new ProcessStartInfo(manager)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["JAVA_HOME"] = java;
        start.Environment.Remove("JAVA_TOOL_OPTIONS");
        // On Windows sdkmanager is a batch file, which splits an argument at a semicolon unless it is
        // quoted, and .NET quotes one only where it has a space: platforms;android-36 came to it as
        // two packages, neither of them one.
        string[] arguments = [$"--sdk_root={sdk}", .. packages];
        if (OperatingSystem.IsWindows())
        {
            start.Arguments = string.Join(' ', arguments.Select(argument => $"\"{argument}\""));
        }
        else
        {
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }
        }

        progress?.Report(new WebBuildSupportProgress("Installing the Android SDK and NDK", 0f));
        using Process installing = Process.Start(start) ?? throw new IOException("the Android SDK's sdkmanager could not be started");
        using CancellationTokenRegistration stopping = stop.Register(() =>
        {
            try
            {
                installing.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Ended already.
            }
        });
        Task<string> errors = installing.StandardError.ReadToEndAsync(stop);

        string? asked = null;
        string? refused = null;
        List<string> lines = [];
        // Its steps — a package's download, its address then dots as it comes, and its unzipping —
        // are said as the first dots come, as a line ends only once its step has.
        int started = 0;
        bool told = false;
        var line = new StringBuilder();
        char[] one = new char[1];
        while (await installing.StandardOutput.ReadAsync(one, stop).ConfigureAwait(false) > 0)
        {
            if (one[0] is '\r' or '\n')
            {
                Said(line.ToString());
                line.Clear();
                told = false;
                continue;
            }

            line.Append(one[0]);
            if (!told && line.Length > 3 && line.ToString().EndsWith("...", StringComparison.Ordinal))
            {
                told = true;
                Step(line.ToString().TrimEnd('.'));
            }
            if (line.ToString().TrimEnd().EndsWith("(y/N):", StringComparison.Ordinal))
            {
                bool yes = licenseAccepted && asked == SdkLicense;
                if (!yes)
                {
                    refused ??= asked ?? "a license";
                }

                await installing.StandardInput.WriteLineAsync(yes ? "y" : "N").ConfigureAwait(false);
                await installing.StandardInput.FlushAsync(stop).ConfigureAwait(false);
                line.Clear();
            }
        }

        await installing.WaitForExitAsync(stop).ConfigureAwait(false);
        if (refused is not null)
        {
            throw new IOException($"the Android SDK's sdkmanager asked for {refused} to be accepted, which was not");
        }

        if (installing.ExitCode != 0)
        {
            string said = (await errors.ConfigureAwait(false)).Trim();
            throw new IOException($"the Android SDK's sdkmanager could not install {string.Join(", ", packages)}{(said.Length > 0 ? $": {said}" : string.Empty)}");
        }

        // platforms;android-36 is installed in platforms/android-36.
        string[] lacking = [.. packages.Where(package => !Directory.Exists(Path.Combine(sdk, package.Replace(';', Path.DirectorySeparatorChar))))];
        if (lacking.Length > 0)
        {
            string said = string.Join(" ", lines.TakeLast(3));
            throw new IOException($"the Android SDK's sdkmanager did not install {string.Join(", ", lacking)}{(said.Length > 0 ? $": {said}" : string.Empty)}");
        }

        void Said(string text)
        {
            if (text.Trim().Length > 0 && !text.StartsWith('['))
            {
                lines.Add(text.Trim());
            }

            Match license = Regex.Match(text, @"^License (\S+):$");
            if (license.Success)
            {
                asked = license.Groups[1].Value;
            }

            Match done = Regex.Match(text, @"^\[[= ]*\]\s*(\d+)%\s*(.*)$");
            if (done.Success)
            {
                float fraction = int.Parse(done.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) / 100f;
                progress?.Report(new WebBuildSupportProgress($"Installing the Android SDK and NDK · {done.Groups[2].Value.Trim()}", fraction));
            }
        }

        // A package's download begun, or its unzipping: each package a share of the way. The first after the license
        // begins with the space the question "Accept? (y/N): " ends with, answered as its colon came.
        void Step(string said)
        {
            string text = said.TrimStart();
            if (text.StartsWith("https://", StringComparison.Ordinal))
            {
                started++;
                progress?.Report(new WebBuildSupportProgress($"Installing the Android SDK and NDK · downloading {text[(text.LastIndexOf('/') + 1)..]} ({started} of {packages.Count})", (started - 1f) / packages.Count));
            }
            else if (text.StartsWith("Unzipping ", StringComparison.Ordinal))
            {
                progress?.Report(new WebBuildSupportProgress($"Installing the Android SDK and NDK · unpacking {text["Unzipping ".Length..]} ({Math.Max(1, started)} of {packages.Count})", (Math.Max(1, started) - 0.5f) / packages.Count));
            }
        }
    }

    /// <summary>rustup adding each of Android's targets not added yet, one after the other.</summary>
    private static async Task AddRustTargets(CancellationToken stop)
    {
        foreach (string target in RustTargets.Where(target => !RustTargetAdded(RustHome(), target)))
        {
            await WebBuildSupport.AddRustTarget(target, stop).ConfigureAwait(false);
        }
    }

    /// <summary>Where the SDK is looked for: the editor's own first, then where Android Studio and Visual Studio install it.</summary>
    private static IEnumerable<string> SdkPlacesWith(string folder) => SdkPlaces().Prepend(Path.Combine(folder, "sdk"));

    /// <summary>Where Java is looked for: where installers put it, then the editor's own.</summary>
    private static IEnumerable<string> JavaPlacesWith(string folder) => JavaPlaces().Append(Path.Combine(folder, "java", "*"));

    private static ToolArchive Temurin(string platform, string extension, string sha256, long size)
    {
        string release = JavaRelease.Replace("+", "%2B", StringComparison.Ordinal);
        string file = $"OpenJDK21U-jdk_{platform}_hotspot_{JavaRelease.Replace('+', '_')}.{extension}";
        return new ToolArchive(new Uri($"https://github.com/adoptium/temurin21-binaries/releases/download/jdk-{release}/{file}"), sha256, size);
    }

    private static ToolArchive Tools(string platform, string sha1, long size) =>
        new(new Uri($"https://dl.google.com/android/repository/commandlinetools-{platform}-{CommandLineToolsBuild}_latest.zip"), sha1, size, Sha1: true);
}
