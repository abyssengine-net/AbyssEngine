using System.Runtime.InteropServices;

namespace Abyss.Editor.App;

/// <summary>
/// The .NET SDK's <c>dotnet</c>, which builds a game's C#. The editor that the Hub installs carries its own runtime, so
/// it is not run by one the SDK is part of and has to look for one: where a test run says its host is, the
/// installation running the editor where one does, then the first that has an SDK of the editor's .NET among
/// <c>DOTNET_ROOT</c>'s, the person's own (where the Hub and dotnet-install put one), the platform's usual places and
/// the path's.
/// </summary>
/// <remarks>
/// An editor started from the Dock or a desktop is not given the path a terminal has, so the places the SDK's
/// installers use are looked in by name.
/// </remarks>
internal static class DotNetSdk
{
    private static readonly string File = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

    /// <summary>The <c>dotnet</c> to build with: this computer's, or <c>dotnet</c> for the path to have where none is found.</summary>
    public static string Find() => Find(
        Environment.GetEnvironmentVariable,
        Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", File)),
        Usual(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
        Environment.Version.Major);

    /// <summary>
    /// The <c>dotnet</c> to build with, from <paramref name="environment"/>'s variables, <paramref name="running"/> —
    /// the host of the installation the editor's runtime is in, where it is in one — and <paramref name="usual"/>,
    /// the places looked in after <c>DOTNET_ROOT</c>; one there with an SDK of .NET <paramref name="major"/>.
    /// </summary>
    internal static string Find(Func<string, string?> environment, string running, IEnumerable<string> usual, int major)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(usual);

        if (environment("DOTNET_HOST_PATH") is { Length: > 0 } host && System.IO.File.Exists(host))
        {
            return host;
        }

        if (System.IO.File.Exists(running))
        {
            return running;
        }

        IEnumerable<string> roots = usual;
        if (environment("DOTNET_ROOT") is { Length: > 0 } root)
        {
            roots = roots.Prepend(root);
        }

        if (environment("PATH") is { Length: > 0 } path)
        {
            roots = roots.Concat(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        foreach (string folder in roots)
        {
            string dotnet = Path.Combine(folder, File);
            if (System.IO.File.Exists(dotnet) && HasSdk(Resolved(dotnet), major))
            {
                return dotnet;
            }
        }

        return "dotnet";
    }

    /// <summary>
    /// Where the SDK's installers put it, in order: the person's own installation (dotnet-install's, and the Hub's),
    /// then the platform's — Program Files on Windows, <c>/usr/local/share/dotnet</c> on a Mac, which Microsoft's
    /// installer and Homebrew's cask use, and on Linux Microsoft's and the distributions' packages' folders.
    /// </summary>
    internal static IReadOnlyList<string> Usual(Func<string, string?> environment, string home)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (OperatingSystem.IsWindows())
        {
            string local = environment("LOCALAPPDATA") is { Length: > 0 } set ? set : Path.Combine(home, "AppData", "Local");
            string programs = environment("ProgramFiles") is { Length: > 0 } files ? files : @"C:\Program Files";
            return [Path.Combine(local, "Microsoft", "dotnet"), Path.Combine(programs, "dotnet")];
        }

        string own = Path.Combine(home, ".dotnet");
        return OperatingSystem.IsMacOS()
            ? [own, "/usr/local/share/dotnet", "/opt/homebrew/share/dotnet"]
            : [own, "/usr/share/dotnet", "/usr/lib/dotnet", "/usr/local/share/dotnet", "/usr/lib64/dotnet"];
    }

    // Where a dotnet on the path is a link to the one in its installation, as /usr/local/bin/dotnet is.
    private static string Resolved(string dotnet)
    {
        try
        {
            return new FileInfo(dotnet).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? dotnet;
        }
        catch (IOException)
        {
            return dotnet;
        }
    }

    // Whether the installation of this dotnet has an SDK of .NET major: a folder of its version under sdk/.
    private static bool HasSdk(string dotnet, int major)
    {
        string sdks = Path.Combine(Path.GetDirectoryName(dotnet)!, "sdk");
        return Directory.Exists(sdks)
            && Directory.EnumerateDirectories(sdks).Any(sdk => Version.TryParse(Path.GetFileName(sdk).Split('-')[0], out Version? version) && version.Major == major);
    }
}
