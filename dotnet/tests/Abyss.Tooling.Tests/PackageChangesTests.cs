using Abyss.Core;

namespace Abyss.Tooling.Tests;

/// <summary>
/// A game's copy of a package compared with what it was installed as - each file changed, added and
/// gone - and put back as the registry has its version, the person's versions into the trash; all
/// of it, or nothing where a file is held or the trash will not take them.
/// </summary>
public sealed class PackageChangesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-changes-" + Guid.NewGuid().ToString("N"));

    public PackageChangesTests()
    {
        Write("made/package.json", """{ "abyssPackage": 1, "id": "acme.rocks", "version": "1.0.0" }""");
        Write("made/assets/models/rock.glb", "rock");
        Write("made/assets/models/rock.glb.abyss", "{ \"version\": 1 }");
        Write("made/shaders/noise.wgsl", "fn noise() {}");
        Write("made/scripts/Rock.cs", "namespace Acme.Rocks;");
        Registry.Export(Path.Combine(_root, "made"), "1.0.0");
        Registry.Install("acme.rocks", "1.0.0", Home);
    }

    private PackageRegistry Registry => new(Path.Combine(_root, "registry"));

    private string Home => Path.Combine(_root, "game");

    private string Package => Path.Combine(Home, "packages", "acme.rocks");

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

    private void Write(string path, string text)
    {
        string full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    /// <summary>Every file under a folder, by path in it, with what it holds.</summary>
    private static Dictionary<string, string> Contents(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(file => Path.GetRelativePath(folder, file).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);

    /// <summary>The game's copy changed in each way a copy can be: a file written, one added in a folder of its own, one deleted.</summary>
    private void Change()
    {
        Write("game/packages/acme.rocks/assets/models/rock.glb", "rock, chipped");
        Write("game/packages/acme.rocks/assets/extra/pebble.png", "pebble");
        File.Delete(Path.Combine(Package, "shaders", "noise.wgsl"));
    }

    /// <summary>
    /// A package as it was installed has changed nothing; written to, added to and taken from, each
    /// is said, a file written again with the length it had among them; one made here, with no
    /// original, has nothing to differ from.
    /// </summary>
    [Fact]
    public void WhatACopyHasChangedIsFound()
    {
        Assert.False(Assert.IsType<PackageChanges>(PackageFiles.ChangesOf(Package)).Any);

        Change();
        PackageChanges changes = Assert.IsType<PackageChanges>(PackageFiles.ChangesOf(Package));
        Assert.Equal(["assets/models/rock.glb"], changes.Changed);
        Assert.Equal(["assets/extra/pebble.png"], changes.Added);
        Assert.Equal(["shaders/noise.wgsl"], changes.Gone);
        Assert.Equal(3, changes.Count);

        // The same length, written a moment later: hashed again, and found.
        string script = Path.Combine(Package, "scripts", "Rock.cs");
        File.WriteAllText(script, "namespace Acme.Rocky;");
        File.SetLastWriteTimeUtc(script, File.GetLastWriteTimeUtc(script).AddSeconds(2));
        Assert.Contains("scripts/Rock.cs", PackageFiles.ChangesOf(Package)!.Changed);

        // Written again at its own length and its own time, as a drive keeping times to the second
        // may: not hashed again, until what is known of the package is forgotten.
        DateTime written = File.GetLastWriteTimeUtc(script);
        File.WriteAllText(script, "namespace Acme.Rocks;");
        File.SetLastWriteTimeUtc(script, written);
        Assert.Contains("scripts/Rock.cs", PackageFiles.ChangesOf(Package)!.Changed);
        PackageFiles.Forget(Package);
        Assert.DoesNotContain("scripts/Rock.cs", PackageFiles.ChangesOf(Package)!.Changed);

        File.Delete(Path.Combine(Package, PackageFiles.FileName));
        Assert.Null(PackageFiles.ChangesOf(Package));
    }

    /// <summary>
    /// Put back, the copy is the registry's again - each file changed written as it was, each gone
    /// written again, each added taken out with the folder it was alone in - its hashes kept again,
    /// the person's versions in the trash as one folder named by the package, and a project the
    /// engine wrote beside it left alone.
    /// </summary>
    [Fact]
    public void ACopyIsPutBackAndThePersonsVersionsKept()
    {
        Dictionary<string, string> installed = Contents(Package);
        Change();
        Write("game/packages/acme.rocks/Acme.Rocks.csproj", "<!-- written by the engine from the -->");
        File.Delete(Path.Combine(Package, PackageFiles.FileName));
        string trash = Path.Combine(_root, "trash");
        var trashed = new List<string>();

        PackageChanges put = Registry.Revert("acme.rocks", Home, path =>
        {
            Directory.CreateDirectory(trash);
            Directory.Move(path, Path.Combine(trash, Path.GetFileName(path)));
            trashed.Add(Path.GetFileName(path));
        });

        Assert.Equal((1, 1, 1), (put.Changed.Count, put.Added.Count, put.Gone.Count));
        Assert.Equal(["acme.rocks"], trashed);
        Assert.Equal(
            new Dictionary<string, string> { ["assets/extra/pebble.png"] = "pebble", ["assets/models/rock.glb"] = "rock, chipped" },
            Contents(Path.Combine(trash, "acme.rocks")));

        Dictionary<string, string> now = Contents(Package);
        Assert.True(now.Remove("Acme.Rocks.csproj"), "the engine's project is none of the package's");
        Assert.Equal(installed, now);
        Assert.False(Directory.Exists(Path.Combine(Package, "assets", "extra")));
        Assert.False(PackageFiles.ChangesOf(Package)!.Any);
        Assert.False(Directory.EnumerateFileSystemEntries(Path.Combine(Home, "obj", "reverting")).Any(), "nothing is left aside");

        // As it was, nothing is done and nothing trashed.
        Assert.False(Registry.Revert("acme.rocks", Home, _ => trashed.Add("again")).Any);
        Assert.Equal(["acme.rocks"], trashed);
    }

    /// <summary>
    /// One the game has not, and one whose version the registry has not, is refused; one the trash
    /// will not take the person's versions of is as it was.
    /// </summary>
    [Fact]
    public void WhatCannotBePutBackIsRefused()
    {
        Assert.Equal("the game has no acme.none", Assert.Throws<InvalidOperationException>(() => Registry.Revert("acme.none", Home, _ => { })).Message);

        Change();
        Dictionary<string, string> changed = Contents(Package);
        IOException refused = Assert.Throws<IOException>(() => Registry.Revert("acme.rocks", Home, _ => throw new IOException("no trash on this drive")));
        Assert.Equal("no trash on this drive", refused.Message);
        Assert.Equal(changed, Contents(Package));

        File.Delete(Registry.ArchiveOf("acme.rocks", "1.0.0"));
        Assert.Equal(
            "the registry has no acme.rocks 1.0.0 to put it back as",
            Assert.Throws<InvalidOperationException>(() => Registry.Revert("acme.rocks", Home, _ => { })).Message);
    }

    /// <summary>
    /// One a file of which another program has open is not touched: the file said, the person's
    /// versions not trashed. Windows, where a file held that way cannot be written.
    /// </summary>
    [Fact]
    public void ACopyWithAFileHeldIsAsItWas()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Change();
        Dictionary<string, string> changed = Contents(Package);
        string rock = Path.Combine(Package, "assets", "models", "rock.glb");
        var trashed = new List<string>();
        PackageHeldException held;
        using (File.Open(rock, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            held = Assert.Throws<PackageHeldException>(() => Registry.Revert("acme.rocks", Home, trashed.Add));
        }

        Assert.Equal(rock, held.Path);
        Assert.Empty(trashed);
        Assert.Equal(changed, Contents(Package));
    }
}
