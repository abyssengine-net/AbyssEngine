using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Which of a game's packages a build of a Build Profile takes: each the platform is one of its
/// manifest's <c>platforms</c>, and that the game's list puts into the profile's builds, or into every
/// profile's (<see cref="ListedPackage.Profiles"/>). The others are left out of the build whole: their
/// C#, native libraries, Rust, Swift, Java and notices.
/// </summary>
/// <remarks>
/// <para>
/// What it takes must hold together, or the build stops before it compiles anything, saying what to
/// change: two packages of one <c>exclusive</c> kind, two stores for one platform, would each sell in
/// a build that should sell in one; and a package taken whose dependency is left out would not compile.
/// </para>
/// <para>The editor always has every package: what a build leaves out is a build's alone.</para>
/// </remarks>
public static class BuildPackages
{
    /// <summary>What a package's manifest calls <paramref name="platform"/> in its <c>platforms</c>: <c>windows</c>, <c>android</c>.</summary>
    public static string NameOf(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        return platform == GamePlatform.Mac ? "macos" : platform.Name.ToLowerInvariant();
    }

    /// <summary>
    /// Whether a build of <paramref name="profile"/> takes the package <paramref name="package"/>: built for its
    /// platform, and put into its builds by <paramref name="listed"/>, the game's list's entry of it, or with none.
    /// </summary>
    public static bool Takes(BuildProfile profile, PackageManifest package, ListedPackage? listed)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(package);

        return (BuildProfiles.PlatformOf(profile) is not { } platform || package.IsFor(NameOf(platform)))
            && (listed is null || listed.IsIn(profile.Id));
    }

    /// <summary>
    /// The ids of the game's packages a build of <paramref name="profile"/> leaves out, in their order, and why
    /// the build cannot be made with the rest, as a sentence; null where it can.
    /// </summary>
    /// <param name="home">The game's folder; empty for none, which has no packages.</param>
    /// <param name="profile">The profile built.</param>
    public static (IReadOnlyList<string> LeftOut, string? Problem) Of(string home, BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(profile);
        if (home.Length == 0)
        {
            return ([], null);
        }

        IReadOnlyDictionary<string, ListedPackage> listed;
        try
        {
            listed = PackageList.Read(home);
        }
        catch (Exception unread) when (unread is FormatException or IOException)
        {
            return ([], $"which packages go into {profile.Name}'s builds is not known, as {unread.Message}");
        }

        IReadOnlyList<InstalledPackage> packages = GamePackages.In(home);
        List<PackageManifest> taken = [];
        List<PackageManifest> leftOut = [];
        foreach (InstalledPackage package in packages)
        {
            (Takes(profile, package.Manifest, listed.GetValueOrDefault(package.Manifest.Id)) ? taken : leftOut).Add(package.Manifest);
        }

        return ([.. leftOut.Select(package => package.Id)], ProblemOf(profile, taken, leftOut));
    }

    /// <summary>Why the packages <paramref name="taken"/> do not hold together in a build of <paramref name="profile"/>; null where they do.</summary>
    internal static string? ProblemOf(BuildProfile profile, IReadOnlyList<PackageManifest> taken, IReadOnlyList<PackageManifest> leftOut)
    {
        foreach (IGrouping<string, PackageManifest> kind in taken.Where(package => package.Exclusive is not null).GroupBy(package => package.Exclusive!, StringComparer.Ordinal))
        {
            if (kind.Count() > 1)
            {
                string named = string.Join(" and ", kind.Select(package => package.DisplayName));
                return $"{named} are each a {kind.Key}, of which a build takes one: in Package Manager, put each into the builds of a profile of its own, and leave the others out of {profile.Name}'s";
            }
        }

        foreach (PackageManifest package in taken)
        {
            if (package.Dependencies.Keys.Select(id => leftOut.FirstOrDefault(left => left.Id == id)).OfType<PackageManifest>().FirstOrDefault() is { } needed)
            {
                return $"{package.DisplayName} needs {needed.DisplayName}, which {profile.Name}'s builds leave out: in Package Manager, put {needed.DisplayName} into them, or leave {package.DisplayName} out too";
            }
        }

        return null;
    }
}
