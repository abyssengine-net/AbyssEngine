using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Abyss.Editor.App.Tests;

/// <summary>The temporary folder the tests make their games in, named as the disk has it.</summary>
/// <remarks>
/// A Mac's temporary folder is under <c>/var</c>, a link to <c>/private/var</c>. A game made there and built is given
/// the engine's projects that its own reference names by paths climbing out of its folder, as NuGet writes them from
/// <c>/var</c>, and MSBuild climbs them from its working folder, which is <c>/private/var</c>'s: they land in
/// <c>/private</c>, where no project is (MSB3202), and a package's project written there names the folder above
/// the game by a path climbing to the root. So <c>TMPDIR</c>, which <see cref="Path.GetTempPath"/> reads at each call
/// and each build a test starts is given, names the folder itself.
/// </remarks>
internal static class TempFolder
{
    [ModuleInitializer]
    [SuppressMessage(
        "Usage",
        "CA2255:The 'ModuleInitializer' attribute should not be used in libraries",
        Justification = "The folder has to be named before any test asks for it, and any test could be the first.")]
    internal static void Resolve()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        string folder = "/";
        foreach (string part in Path.GetTempPath().Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            folder = Path.Combine(folder, part);
            if (new DirectoryInfo(folder).ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                folder = target.FullName;
            }
        }

        Environment.SetEnvironmentVariable("TMPDIR", folder + "/");
    }
}
