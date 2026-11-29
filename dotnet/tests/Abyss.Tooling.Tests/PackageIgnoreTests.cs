using Abyss.Core;

namespace Abyss.Tooling.Tests;

/// <summary>
/// A game's packages/.gitignore: each engine package listed and as it was installed left out; one
/// changed, one keeping no hashes, one listed as the person's own or the project's, and one not listed
/// kept; written whole, and only where it would say something else.
/// </summary>
public sealed class PackageIgnoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-ignore-" + Guid.NewGuid().ToString("N"));

    public PackageIgnoreTests()
    {
        foreach (string id in (string[])["abyss.rocks", "abyss.trees", "abyss.water", "acme.mine"])
        {
            string made = Path.Combine(_root, "made", id);
            Directory.CreateDirectory(Path.Combine(made, "scripts"));
            File.WriteAllText(Path.Combine(made, PackageManifest.FileName), $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "0.0.1" }""");
            File.WriteAllText(Path.Combine(made, "scripts", "Code.cs"), $"namespace {PackageManifest.NamespaceOf(id)};");
            Registry.Export(made, "1.0.0");
            Registry.Install(id, "1.0.0", Game);
        }
    }

    private PackageRegistry Registry => new(Path.Combine(_root, "registry"));

    private string Game => Path.Combine(_root, "game");

    private string Package(string id) => Path.Combine(Game, GamePackages.FolderName, id);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Left out: an engine package listed as the engine's and as installed. Kept: one with a file
    /// changed, one added, one keeping no hashes, one the list says came from elsewhere, and one it
    /// does not list.
    /// </summary>
    [Fact]
    public void OnlyAnEnginePackageAsInstalledIsLeftOut()
    {
        Assert.Equal(["abyss.rocks", "abyss.trees", "abyss.water"], PackageIgnore.Ignorable(Game));

        File.AppendAllText(Path.Combine(Package("abyss.rocks"), "scripts", "Code.cs"), " // mine");
        File.WriteAllText(Path.Combine(Package("abyss.trees"), "scripts", "More.cs"), "namespace Abyss.Trees;");
        Assert.Equal(["abyss.water"], PackageIgnore.Ignorable(Game));

        File.Delete(Path.Combine(Package("abyss.water"), PackageFiles.FileName));
        Assert.Empty(PackageIgnore.Ignorable(Game));

        // As installed again, but listed as the person's own, then not at all.
        File.WriteAllText(Path.Combine(Package("abyss.rocks"), "scripts", "Code.cs"), "namespace Abyss.Rocks;");
        Assert.Equal(["abyss.rocks"], PackageIgnore.Ignorable(Game));
        PackageList.Note(Game, "abyss.rocks", "1.0.0", PackageSource.Assets);
        Assert.Empty(PackageIgnore.Ignorable(Game));
        PackageList.Forget(Game, "abyss.rocks");
        Assert.Empty(PackageIgnore.Ignorable(Game));

        // And none where the list cannot be read.
        File.WriteAllText(PackageList.FileIn(Game), "{ broken");
        Assert.Empty(PackageIgnore.Ignorable(Game));
    }

    /// <summary>The file says what it is, leaves out what a build writes inside a package, and each package left out, in order.</summary>
    [Fact]
    public void TheFileLeavesOutWhatABuildWritesAndEachPackageAsInstalled()
    {
        Assert.Equal(
            """
            # Written whole by the AbyssEngine editor as the game's packages change: a line added here is
            # lost. Put rules of your own in the game's .gitignore.

            # The project each build writes beside a package's manifest.
            /*/*.csproj

            # The engine's packages as they were installed: settings/packages.json lists them, and every
            # build puts them back from the registry. A package with a file changed is kept in git.
            /abyss.rocks/
            /abyss.water/

            """.ReplaceLineEndings("\n"),
            PackageIgnore.TextOf(["abyss.water", "abyss.rocks"]));
    }

    /// <summary>Written where it would say something else, or is not there; not where it says the same; never for a game with no packages folder.</summary>
    [Fact]
    public void TheFileIsWrittenOnlyWhereItChanges()
    {
        string file = PackageIgnore.FileIn(Game);
        Assert.True(PackageIgnore.Write(Game, ["abyss.rocks"]));
        Assert.Equal(PackageIgnore.TextOf(["abyss.rocks"]), File.ReadAllText(file));
        Assert.False(PackageIgnore.Write(Game, ["abyss.rocks"]));

        // Checked out with Windows' line endings, as Git does with core.autocrlf: the same, and left as
        // it is, which Git would otherwise list as changed.
        string windows = PackageIgnore.TextOf(["abyss.rocks"]).ReplaceLineEndings("\r\n");
        File.WriteAllText(file, windows);
        Assert.False(PackageIgnore.Write(Game, ["abyss.rocks"]));
        Assert.Equal(windows, File.ReadAllText(file));

        File.AppendAllText(file, "/mine/\n");
        Assert.True(PackageIgnore.Write(Game, ["abyss.rocks"]));
        Assert.Equal(PackageIgnore.TextOf(["abyss.rocks"]), File.ReadAllText(file));

        Assert.True(PackageIgnore.Write(Game, []));
        Assert.DoesNotContain("/abyss.rocks/", File.ReadAllText(file), StringComparison.Ordinal);

        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);
        Assert.False(PackageIgnore.Write(empty, ["abyss.rocks"]));
        Assert.False(File.Exists(PackageIgnore.FileIn(empty)));
    }
}
