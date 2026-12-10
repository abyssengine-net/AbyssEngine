using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>The Xcode an iOS build is made with: its Developer folder, which the build names to the tools in <c>DEVELOPER_DIR</c>, and its iOS SDK's version.</summary>
/// <param name="Developer">Xcode's Developer folder, <c>/Applications/Xcode.app/Contents/Developer</c>.</param>
/// <param name="Sdk">The version of its SDKs for iOS and the Simulator, <c>26.1</c>.</param>
public sealed record IOSTools(string Developer, string Sdk);

/// <summary>
/// What an app's <c>Info.plist</c> says of the Xcode and the Mac that built it, as Xcode writes it,
/// which App Store Connect reads to tell an SDK and an Xcode it takes from one it does not.
/// </summary>
/// <param name="Xcode">Xcode's version as <c>DTXcode</c> says it: <c>2611</c> for 26.1.1.</param>
/// <param name="XcodeBuild">Xcode's build, <c>DTXcodeBuild</c>: <c>17B100</c>.</param>
/// <param name="SdkBuild">The SDK's build, <c>DTSDKBuild</c> and <c>DTPlatformBuild</c>: <c>23B77</c>.</param>
/// <param name="MachineBuild">The Mac's macOS build, <c>BuildMachineOSBuild</c>: <c>25F84</c>.</param>
public sealed record XcodeToolchain(string Xcode, string XcodeBuild, string SdkBuild, string MachineBuild);

/// <summary>Finds Xcode for an iOS build: where it is, or null with what is missing; see <see cref="IOSBuildSupport.Find(out IReadOnlyList{string})"/>.</summary>
public delegate IOSTools? IOSToolsFinder(out IReadOnlyList<string> missing);

/// <summary>
/// What an iOS build needs on a Mac: Xcode with its iOS and Simulator SDKs, and Rust's two iOS
/// targets, which a build adds when missing (<see cref="AddRustTargets"/>).
/// </summary>
/// <remarks>
/// <para>
/// Xcode is the first with both SDKs of: the one <c>DEVELOPER_DIR</c> names, the one
/// <c>xcode-select</c> names, and the newest in <c>/Applications</c>. <c>xcode-select</c> often names
/// the Command Line Tools, which have no iOS SDK, and nobody needs to switch it: the build passes the
/// Xcode found to NativeAOT, rustc and cc in <c>DEVELOPER_DIR</c>, which <c>xcrun</c> reads first.
/// </para>
/// <para>
/// Any iOS SDK works: an app built with the iOS 27 SDK or later launches only with UIKit's scene life
/// cycle ("UIScene life cycle is required for apps built with this SDK"), which every app the editor
/// builds adopts, its <c>Info.plist</c> declaring a scene manifest (<see cref="IOSBundle.InfoPlist"/>)
/// and its winit attaching the window to the scene (<c>rust/patches/winit</c>).
/// </para>
/// </remarks>
public static class IOSBuildSupport
{
    /// <summary>Rust's targets for an iPhone and for the Simulator, which rustup adds.</summary>
    public static IReadOnlyList<string> RustTargets { get; } = ["aarch64-apple-ios", "aarch64-apple-ios-sim"];

    /// <summary>
    /// Where Xcode is; or null, with what is missing, each as a sentence's end says it, where none
    /// can build for iOS. Asked of this Mac: its environment, <c>xcode-select</c> and <c>/Applications</c>.
    /// </summary>
    public static IOSTools? Find(out IReadOnlyList<string> missing) =>
        Find(Environment.GetEnvironmentVariable("DEVELOPER_DIR"), Selected(), Installed("/Applications"), out missing);

    /// <summary>
    /// Where Xcode is of the folders given: <paramref name="environment"/>'s, <paramref name="selected"/>'s,
    /// then each of <paramref name="applications"/>' Developer folders; see <see cref="Find(out IReadOnlyList{string})"/>.
    /// </summary>
    /// <param name="environment">What <c>DEVELOPER_DIR</c> says; null for nothing.</param>
    /// <param name="selected">What <c>xcode-select -p</c> says; null for nothing.</param>
    /// <param name="applications">The Xcodes installed, each app's whole path.</param>
    /// <param name="missing">What is missing where it returns null; empty otherwise.</param>
    internal static IOSTools? Find(string? environment, string? selected, IEnumerable<string> applications, out IReadOnlyList<string> missing)
    {
        ArgumentNullException.ThrowIfNull(applications);

        List<IOSTools> xcodes = [];
        IEnumerable<string?> folders = [environment, selected, .. applications.Select(app => Path.Combine(app, "Contents", "Developer"))];
        foreach (string folder in folders.OfType<string>().Where(folder => folder.Length > 0).Distinct(StringComparer.Ordinal))
        {
            if (SdkVersion(folder) is { } sdk && !xcodes.Any(found => found.Developer == folder))
            {
                xcodes.Add(new IOSTools(folder, sdk));
            }
        }

        if (xcodes.FirstOrDefault() is { } usable)
        {
            missing = [];
            return usable;
        }

        missing = ["Xcode, from the App Store, with its iOS platform (Xcode > Settings > Components)"];
        return null;
    }

    /// <summary>
    /// The Developer folder of an Xcode on this Mac whose <c>actool</c> compiles a Mac app's icon of
    /// Apple's newer layers; null where there is none, as with the Command Line Tools alone. Looked
    /// for where <see cref="Find(out IReadOnlyList{string})"/> looks, with no iOS platform needed.
    /// </summary>
    public static string? IconCompiler() =>
        IconCompiler(Environment.GetEnvironmentVariable("DEVELOPER_DIR"), Selected(), Installed("/Applications"));

    /// <summary>
    /// The first of <paramref name="environment"/>'s, <paramref name="selected"/>'s and each of
    /// <paramref name="applications"/>' Developer folders that has <c>actool</c>; null for none.
    /// </summary>
    internal static string? IconCompiler(string? environment, string? selected, IEnumerable<string> applications)
    {
        ArgumentNullException.ThrowIfNull(applications);

        IEnumerable<string?> folders = [environment, selected, .. applications.Select(app => Path.Combine(app, "Contents", "Developer"))];
        return folders.OfType<string>().FirstOrDefault(folder => folder.Length > 0 && File.Exists(Path.Combine(folder, "usr", "bin", "actool")));
    }

    /// <summary>
    /// The version of the SDKs for iOS and the Simulator in a Developer folder, as each SDK's
    /// <c>SDKSettings.json</c> says it; null where either is not there, as in the Command Line Tools.
    /// </summary>
    /// <param name="developer">A Developer folder, Xcode's or the Command Line Tools'.</param>
    internal static string? SdkVersion(string developer)
    {
        string? Version(string platform)
        {
            string settings = Path.Combine(developer, "Platforms", platform + ".platform", "Developer", "SDKs", platform + ".sdk", "SDKSettings.json");
            try
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(settings));
                return document.RootElement.TryGetProperty("Version", out JsonElement version) && version.ValueKind == JsonValueKind.String ? version.GetString() : null;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
        }

        return Version("iPhoneOS") is { } device && Version("iPhoneSimulator") is not null ? device : null;
    }

    /// <summary>
    /// What an app built with <paramref name="tools"/>, for the Simulator or a device, says of its
    /// Xcode and this Mac (<see cref="XcodeToolchain"/>), read from Xcode's <c>version.plist</c>, the
    /// SDK's <c>SystemVersion.plist</c> and macOS's; null where one cannot be read.
    /// </summary>
    public static XcodeToolchain? Toolchain(IOSTools tools, bool simulator) =>
        Toolchain(tools, simulator, "/System/Library/CoreServices/SystemVersion.plist");

    /// <summary>As <see cref="Toolchain(IOSTools, bool)"/>, macOS's own <c>SystemVersion.plist</c> at <paramref name="machine"/>.</summary>
    internal static XcodeToolchain? Toolchain(IOSTools tools, bool simulator, string machine)
    {
        ArgumentNullException.ThrowIfNull(tools);
        string platform = simulator ? "iPhoneSimulator" : "iPhoneOS";
        string sdk = Path.Combine(tools.Developer, "Platforms", platform + ".platform", "Developer", "SDKs", platform + ".sdk", "System", "Library", "CoreServices", "SystemVersion.plist");
        string? xcode = Read(Path.GetFullPath(Path.Combine(tools.Developer, "..", "version.plist")), "CFBundleShortVersionString");
        return xcode is not null
            && XcodeNumber(xcode) is { } number
            && Read(Path.GetFullPath(Path.Combine(tools.Developer, "..", "version.plist")), "ProductBuildVersion") is { } xcodeBuild
            && Read(sdk, "ProductBuildVersion") is { } sdkBuild
            && Read(machine, "ProductBuildVersion") is { } machineBuild
                ? new XcodeToolchain(number, xcodeBuild, sdkBuild, machineBuild)
                : null;

        static string? Read(string plist, string key)
        {
            try
            {
                return System.Xml.Linq.XDocument.Load(plist).Root?.Element("dict")?.Elements("key")
                    .FirstOrDefault(said => said.Value == key)?.ElementsAfterSelf().FirstOrDefault()?.Value is { Length: > 0 } value ? value : null;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or System.Xml.XmlException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Xcode's version as <c>DTXcode</c> says it, its major in two digits, its minor and its patch in
    /// one each: <c>2611</c> for 26.1.1, <c>1640</c> for 16.4; null for one that is not numbers.
    /// </summary>
    internal static string? XcodeNumber(string version)
    {
        string[] parts = version.Split('.');
        int[] numbers = new int[3];
        for (int at = 0; at < parts.Length; at++)
        {
            if (at > 2 || !int.TryParse(parts[at], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[at]) || (at > 0 && numbers[at] > 9))
            {
                return null;
            }
        }

        return numbers[0] is >= 1 and <= 99 ? string.Create(CultureInfo.InvariantCulture, $"{numbers[0]:00}{numbers[1]}{numbers[2]}") : null;
    }

    /// <summary>The Xcodes in a folder, <c>Xcode.app</c> and <c>Xcode-beta.app</c> among them, the newest name first; none where it cannot be read.</summary>
    internal static IEnumerable<string> Installed(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.GetDirectories(folder, "Xcode*.app").Order(StringComparer.Ordinal).Reverse()]
                : [];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>What <c>xcode-select -p</c> says, the Developer folder this Mac's tools use; null where it says nothing or is not here.</summary>
    private static string? Selected()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        try
        {
            using Process? selecting = Process.Start(new ProcessStartInfo("xcode-select", "-p")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (selecting is null)
            {
                return null;
            }

            string said = selecting.StandardOutput.ReadToEnd().Trim();
            selecting.WaitForExit();
            return selecting.ExitCode == 0 && said.Length > 0 ? said : null;
        }
        catch (Exception missing) when (missing is Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary><c>rustup target add</c> each of Rust's iOS targets not added yet, as a build starts; nothing where both are.</summary>
    /// <exception cref="IOException">rustup could not be started, or could not add one.</exception>
    public static async Task AddRustTargets(CancellationToken stop)
    {
        string rustup = AndroidBuildSupport.RustHome();
        foreach (string target in RustTargets.Where(target => !AndroidBuildSupport.RustTargetAdded(rustup, target)))
        {
            await WebBuildSupport.AddRustTarget(target, stop).ConfigureAwait(false);
        }
    }
}
