using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's own packages, which the editor carries beside itself - <c>packages/abyss.physics2d</c>,
/// each a package's folder as the engine's repository keeps it, its native libraries for every
/// platform built in - offered to the package registry as the editor starts, so the Package Manager
/// has them to add to a game as it has any other.
/// </summary>
/// <remarks>
/// Each put in at the version its manifest gives, the engine's own, and again at that version where
/// its files changed, as the engine's own builds change them while its version stays; nothing is
/// done where the registry holds it as it is (<see cref="PackageRegistry.Offer"/>). A game that has
/// one keeps the copy it was given.
/// </remarks>
public static class EnginePackages
{
    /// <summary>What the folder beside the editor the packages are in is called.</summary>
    public const string FolderName = "packages";

    /// <summary>
    /// Offers the packages in <paramref name="from"/> - the editor's own - to <paramref name="registry"/>;
    /// nothing at all where the editor carries none.
    /// </summary>
    /// <returns>What was done, a line each for the log, and what could not be, a line each; empty where everything was as it is.</returns>
    public static (IReadOnlyList<string> Said, IReadOnlyList<string> Refused) Offer(string from, PackageRegistry registry)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentNullException.ThrowIfNull(registry);

        List<string> said = [];
        List<string> refused = [];
        if (!Directory.Exists(from))
        {
            return (said, refused);
        }

        foreach (string folder in Directory.EnumerateDirectories(from).Where(folder => File.Exists(Path.Combine(folder, PackageManifest.FileName))).Order(StringComparer.Ordinal))
        {
            try
            {
                (string archive, bool written) = registry.Offer(folder);
                if (written)
                {
                    said.Add($"the engine's package {Path.GetFileName(folder)} offered to every game, in the registry: {archive}");
                }
            }
            catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                refused.Add($"the engine's package {Path.GetFileName(folder)} could not be put in the registry: {error.Message}");
            }
        }

        return (said, refused);
    }
}
