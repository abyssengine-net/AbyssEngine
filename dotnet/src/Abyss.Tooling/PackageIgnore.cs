using System.Text;
using Abyss.Core;

namespace Abyss.Tooling;

/// <summary>
/// A game's <c>packages/.gitignore</c>, which the editor writes whole: each engine package as it was
/// installed is left out of git, since <c>settings/packages.json</c> lists it and every build puts it
/// back from the registry; one with a file changed is kept in git, as is every package that is not the
/// engine's, which a registry may not have when the game is built elsewhere.
/// </summary>
/// <remarks>
/// The game's own <c>.gitignore</c> is never touched: what a person adds goes there, and this file is
/// written again as the game's packages change.
/// </remarks>
public static class PackageIgnore
{
    /// <summary>The file, in the game's <c>packages</c> folder.</summary>
    public const string FileName = ".gitignore";

    /// <summary>What it is called in a game's folder: <c>packages/.gitignore</c>.</summary>
    public const string PathName = GamePackages.FolderName + "/" + FileName;

    /// <summary>The file in the game <paramref name="game"/>.</summary>
    public static string FileIn(string game) => Path.Combine(game, GamePackages.FolderName, FileName);

    /// <summary>
    /// The packages the game may leave out of git, by id, in order: each <c>settings/packages.json</c>
    /// lists as the engine's whose copy is as it was installed - every file it carries as its hashes
    /// say, none added or gone. A copy keeping no hashes is not known to be unchanged, and is kept. None
    /// where the list cannot be read.
    /// </summary>
    public static IReadOnlyList<string> Ignorable(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        IReadOnlyDictionary<string, ListedPackage> listed;
        try
        {
            listed = PackageList.Read(game);
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return [.. GamePackages.In(game)
            .Where(package => listed.TryGetValue(package.Manifest.Id, out ListedPackage? entry) && entry.From == PackageSource.Abyss)
            .Where(package => PackageFiles.ChangesOf(package.Folder) is { Any: false })
            .Select(package => package.Manifest.Id)
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>What the file says, leaving out <paramref name="ignored"/> and what a build writes inside a package.</summary>
    public static string TextOf(IEnumerable<string> ignored)
    {
        ArgumentNullException.ThrowIfNull(ignored);

        var text = new StringBuilder();
        text.Append("# Written whole by the AbyssEngine editor as the game's packages change: a line added here is\n");
        text.Append("# lost. Put rules of your own in the game's .gitignore.\n");
        text.Append('\n');
        text.Append("# The project each build writes beside a package's manifest.\n");
        text.Append("/*/*.csproj\n");
        text.Append('\n');
        text.Append("# The engine's packages as they were installed: settings/packages.json lists them, and every\n");
        text.Append("# build puts them back from the registry. A package with a file changed is kept in git.\n");
        foreach (string id in ignored.Order(StringComparer.Ordinal))
        {
            text.Append('/').Append(id).Append("/\n");
        }

        return text.ToString();
    }

    /// <summary>
    /// Writes the file leaving out <paramref name="ignored"/>, where it says anything else or is not
    /// there; whether it was written. Nothing is written for a game with no <c>packages</c> folder,
    /// nor where only the file's line endings differ: Git checks it out with Windows' where it is set
    /// to, and lists it as changed once it is written again with the others.
    /// </summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public static bool Write(string game, IEnumerable<string> ignored)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        if (!Directory.Exists(Path.GetDirectoryName(file)))
        {
            return false;
        }

        string text = TextOf(ignored);
        if (File.Exists(file) && File.ReadAllText(file).ReplaceLineEndings("\n") == text)
        {
            return false;
        }

        File.WriteAllText(file, text, new UTF8Encoding(false));
        return true;
    }
}
