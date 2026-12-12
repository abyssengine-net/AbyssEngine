using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// A file's identity, which outlives where the file happens to sit.
/// </summary>
/// <remarks>
/// <b>The bug this exists to prevent is a silent one.</b> A scene names its files by path, so
/// moving a model into a subfolder empties every scene that used it - the entities load, the
/// meshes do not, and nothing says so. Most of these tests therefore move a file and check that
/// something still finds it.
/// </remarks>
public sealed class AssetDatabaseTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"abyss-db-{Guid.NewGuid():N}");

    public AssetDatabaseTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    private string Write(string relative, string contents = "x")
    {
        string full = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, contents);
        return full;
    }

    /// <summary>Every file gets an identity, written in a sidecar beside it.</summary>
    [Fact]
    public void EveryFileGetsAnIdentity()
    {
        Write("models/pyramid.gltf");
        Write("textures/checker.png");

        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.Equal(2, database.Count);
        Assert.Empty(database.Notes);

        AssetGuid model = database.IdOf("models/pyramid.gltf");
        Assert.True(model.Known);
        Assert.Equal("models/pyramid.gltf", database.PathOf(model));

        // And it is on disk, so another process sees the same identity.
        Assert.True(File.Exists(Path.Combine(_root, "models", "pyramid.gltf.abyss")));
    }

    /// <summary>The sidecar is not called <c>.meta</c>, and that is load-bearing.</summary>
    /// <remarks>
    /// Bevy reads <c>&lt;asset&gt;.meta</c> next to every asset it loads - meta checking is on by
    /// default - and treats one it cannot parse as a hard load failure. A sidecar of ours at that
    /// name would mean the asset does not exist.
    /// </remarks>
    [Fact]
    public void TheSidecarIsNotCalledMeta()
    {
        Assert.Equal(".abyss", AssetDatabase.Sidecar);
        Assert.NotEqual(".meta", AssetDatabase.Sidecar);
        Assert.Equal("models/x.gltf.abyss", AssetDatabase.SidecarFor("models/x.gltf"));
    }

    /// <summary>Sidecars are not themselves assets.</summary>
    [Fact]
    public void SidecarsAreNotAssets()
    {
        Write("models/pyramid.gltf");

        AssetDatabase.Open(_root);
        AssetDatabase again = AssetDatabase.Open(_root);

        Assert.Equal(1, again.Count);
        Assert.Equal(AssetGuid.None, again.IdOf("models/pyramid.gltf.abyss"));
    }

    /// <summary>Scanning twice gives the same identity, which is the whole point.</summary>
    [Fact]
    public void AnIdentityIsMintedOnceAndKept()
    {
        Write("models/pyramid.gltf");

        AssetGuid first = AssetDatabase.Open(_root).IdOf("models/pyramid.gltf");
        AssetGuid second = AssetDatabase.Open(_root).IdOf("models/pyramid.gltf");

        Assert.True(first.Known);
        Assert.Equal(first, second);
    }

    /// <summary>A file that has moved is still found by its identity.</summary>
    /// <remarks>
    /// <b>This is the feature.</b> Everything else here is scaffolding around this one behavior.
    /// </remarks>
    [Fact]
    public void AMovedFileIsStillFound()
    {
        Write("pyramid.gltf");

        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("pyramid.gltf");

        // Moved into a folder, sidecar and all, which is what a file manager or a git mv does.
        Directory.CreateDirectory(Path.Combine(_root, "models"));
        File.Move(Path.Combine(_root, "pyramid.gltf"), Path.Combine(_root, "models/pyramid.gltf"));
        File.Move(
            Path.Combine(_root, "pyramid.gltf.abyss"),
            Path.Combine(_root, "models/pyramid.gltf.abyss"));

        database.Refresh();

        Assert.Equal("models/pyramid.gltf", database.PathOf(id));
        Assert.Equal(id, database.IdOf("models/pyramid.gltf"));

        // And a reference written down before the move resolves to where it is now, label intact.
        Assert.Equal(
            "models/pyramid.gltf#Mesh0/Primitive0",
            database.Resolve(id, "pyramid.gltf#Mesh0/Primitive0"));
    }

    /// <summary>
    /// What an importer made with an identity of its own - a prefab, a clip, a data asset, a sound - is
    /// found by that identity, label and all, wherever its file has moved: the label it was written
    /// with is not put after it a second time.
    /// </summary>
    [Fact]
    public void APartWithAnIdentityOfItsOwnIsFoundLabelAndAll()
    {
        Write("night.camp");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.True(database.SetMade("night.camp", [new MadeAsset("Camp", ImportedKind.Prefab), new MadeAsset("Ember", ImportedKind.Prefab)]));
        AssetGuid ember = AssetGuid.OfPart(database.IdOf("night.camp"), "Ember");

        Directory.CreateDirectory(Path.Combine(_root, "props"));
        File.Move(Path.Combine(_root, "night.camp"), Path.Combine(_root, "props/night.camp"));
        File.Move(Path.Combine(_root, "night.camp.abyss"), Path.Combine(_root, "props/night.camp.abyss"));
        database.Refresh();

        Assert.Equal("props/night.camp#Ember", database.Resolve(ember, "night.camp#Ember"));
    }

    /// <summary>
    /// A file that has moved is still known by where it was, as long as nothing else is there: a
    /// file made in its old place is the answer for that place, and a file that has gone takes its
    /// old places with it.
    /// </summary>
    /// <remarks>
    /// What a scene loaded before the move asks on its save: the world kept the path it loaded
    /// from, and a save has to find the file's identity by it.
    /// </remarks>
    [Fact]
    public void AMovedFileIsKnownByWhereItWas()
    {
        Write("pyramid.gltf");
        Write("ring.gltf");

        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("pyramid.gltf");

        Directory.CreateDirectory(Path.Combine(_root, "models"));
        File.Move(Path.Combine(_root, "pyramid.gltf"), Path.Combine(_root, "models/pyramid.gltf"));
        File.Move(Path.Combine(_root, "pyramid.gltf.abyss"), Path.Combine(_root, "models/pyramid.gltf.abyss"));
        database.Refresh();

        Assert.Equal(id, database.IdOf("pyramid.gltf"));
        Assert.Equal(id, database.IdOf("PYRAMID.gltf#Mesh0/Primitive0"));
        Assert.Equal("models/pyramid.gltf", database.PathOf(id));

        // Moved again, it is known by both of the places it has been.
        File.Move(Path.Combine(_root, "models/pyramid.gltf"), Path.Combine(_root, "models/cone.gltf"));
        File.Move(Path.Combine(_root, "models/pyramid.gltf.abyss"), Path.Combine(_root, "models/cone.gltf.abyss"));
        database.Refresh();

        Assert.Equal(id, database.IdOf("pyramid.gltf"));
        Assert.Equal(id, database.IdOf("models/pyramid.gltf"));
        Assert.Equal("models/cone.gltf", database.Resolve(database.IdOf("pyramid.gltf"), "pyramid.gltf"));

        // A new file where it was is that place's answer from then on.
        Write("pyramid.gltf", "another");
        database.Refresh();

        AssetGuid another = database.IdOf("pyramid.gltf");
        Assert.True(another.Known);
        Assert.NotEqual(id, another);
        Assert.Equal(id, database.IdOf("models/pyramid.gltf"));

        // And that one gone again, the place names nothing: it was taken, so it is no longer where
        // the first file used to be.
        File.Delete(Path.Combine(_root, "pyramid.gltf"));
        File.Delete(Path.Combine(_root, "pyramid.gltf.abyss"));
        database.Refresh();

        Assert.False(database.IdOf("pyramid.gltf").Known);
        Assert.Equal(id, database.IdOf("models/pyramid.gltf"));

        // And gone, the first takes its old places with it.
        File.Delete(Path.Combine(_root, "models/cone.gltf"));
        File.Delete(Path.Combine(_root, "models/cone.gltf.abyss"));
        database.Refresh();

        Assert.False(database.IdOf("models/pyramid.gltf").Known);
        Assert.False(database.IdOf("models/cone.gltf").Known);
        Assert.True(database.IdOf("ring.gltf").Known);
    }

    /// <summary>A reference with no identity falls back to its path.</summary>
    /// <remarks>
    /// Which is every scene written before this existed, every project with no database behind it,
    /// and every file whose sidecar has been lost. None of those is an error.
    /// </remarks>
    [Fact]
    public void AReferenceWithNoIdentityFallsBackToItsPath()
    {
        Write("models/pyramid.gltf");
        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.Equal("models/pyramid.gltf", database.Resolve(AssetGuid.None, "models/pyramid.gltf"));
        Assert.Null(database.Resolve(AssetGuid.None, null));

        // And an identity nothing here carries falls back too, rather than resolving to nothing.
        var stranger = new AssetGuid(Guid.NewGuid());
        Assert.Equal("models/pyramid.gltf", database.Resolve(stranger, "models/pyramid.gltf"));
    }

    /// <summary>An empty database follows paths, exactly as everything did before.</summary>
    [Fact]
    public void AnEmptyDatabaseFollowsPaths()
    {
        Assert.Equal(0, AssetDatabase.Empty.Count);
        Assert.Equal(AssetGuid.None, AssetDatabase.Empty.IdOf("models/pyramid.gltf"));
        Assert.Equal(
            "models/pyramid.gltf",
            AssetDatabase.Empty.Resolve(AssetGuid.None, "models/pyramid.gltf"));
    }

    /// <summary>A label belongs to the path and the identity belongs to the file.</summary>
    /// <remarks>
    /// <c>models/x.gltf#Mesh0/Primitive0</c> is one file and one label, and only the file can be
    /// moved - so the identity is minted for the file and the label rides along.
    /// </remarks>
    [Fact]
    public void ALabelBelongsToThePathAndTheIdentityToTheFile()
    {
        Assert.Equal("models/x.gltf", AssetDatabase.Source("models/x.gltf#Mesh0/Primitive0"));
        Assert.Equal("models/x.gltf", AssetDatabase.Source("models/x.gltf"));
        Assert.Equal("Mesh0/Primitive0", AssetDatabase.Label("models/x.gltf#Mesh0/Primitive0"));
        Assert.Null(AssetDatabase.Label("models/x.gltf"));
        Assert.Null(AssetDatabase.Label("models/x.gltf#"));

        Write("models/x.gltf");
        AssetDatabase database = AssetDatabase.Open(_root);

        // Asking about a labeled path answers about the file it names.
        Assert.Equal(
            database.IdOf("models/x.gltf"),
            database.IdOf("models/x.gltf#Mesh0/Primitive0"));
    }

    /// <summary>Two files carrying one identity is reported and both stay usable.</summary>
    /// <remarks>
    /// Which is what copying a file and its sidecar together produces, and is the one way a scan
    /// can find something genuinely wrong. The first keeps the identity, the second is given a new
    /// one, and the note says so - because the alternative is one of them silently shadowing the
    /// other for ever.
    /// </remarks>
    [Fact]
    public void TwoFilesWithOneIdentityIsReportedAndFixed()
    {
        Write("a.gltf");
        AssetDatabase first = AssetDatabase.Open(_root);
        AssetGuid shared = first.IdOf("a.gltf");

        File.Copy(Path.Combine(_root, "a.gltf"), Path.Combine(_root, "b.gltf"));
        File.Copy(Path.Combine(_root, "a.gltf.abyss"), Path.Combine(_root, "b.gltf.abyss"));

        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.Equal(2, database.Count);
        Assert.Contains(database.Notes, note => note.Contains("same id", StringComparison.Ordinal));
        Assert.NotEqual(database.IdOf("a.gltf"), database.IdOf("b.gltf"));
        Assert.True(database.IdOf("a.gltf").Known);
        Assert.True(database.IdOf("b.gltf").Known);
        Assert.Contains(shared, new[] { database.IdOf("a.gltf"), database.IdOf("b.gltf") });
    }

    /// <summary>A sidecar that cannot be read costs that file its identity and nothing else.</summary>
    [Fact]
    public void AnUnreadableSidecarIsANoteRatherThanAFailure()
    {
        Write("a.gltf");
        Write("a.gltf.abyss", "this is not json");
        Write("b.gltf");

        AssetDatabase database = AssetDatabase.Open(_root, mint: false);

        Assert.Contains(database.Notes, note => note.Contains("a.gltf", StringComparison.Ordinal));
        Assert.Equal(AssetGuid.None, database.IdOf("a.gltf"));

        // And the path still works, which is what everything did before identities existed.
        Assert.Equal("a.gltf", database.Resolve(AssetGuid.None, "a.gltf"));
    }

    /// <summary>A sidecar of another version, later or earlier, is left alone rather than misread.</summary>
    [Theory]
    [InlineData(99)]
    [InlineData(0)]
    public void ASidecarOfAnotherVersionIsLeftAlone(int version)
    {
        Write("a.gltf");
        string said = $$"""{ "version": {{version}}, "guid": "0123456789abcdef0123456789abcdef" }""";
        Write("a.gltf.abyss", said);

        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.Equal(AssetGuid.None, database.IdOf("a.gltf"));
        Assert.Contains(database.Notes, note => note.Contains($"version {version}, and this build reads version 1 alone", StringComparison.Ordinal));

        // The file is untouched, so no build destroys a sidecar it does not read.
        Assert.Equal(said, File.ReadAllText(Path.Combine(_root, "a.gltf.abyss")));
    }

    /// <summary>A read-only scan writes nothing, which is what a shipped project wants.</summary>
    [Fact]
    public void AReadOnlyScanWritesNothing()
    {
        Write("a.gltf");

        AssetDatabase database = AssetDatabase.Open(_root, mint: false);

        Assert.Equal(0, database.Count);
        Assert.False(File.Exists(Path.Combine(_root, "a.gltf.abyss")));
    }

    /// <summary>
    /// A copy of a file is given a sidecar of its own: what the original says of how it is read,
    /// under another identity, so a scan finds two assets and no clash.
    /// </summary>
    [Fact]
    public void ACopyIsGivenTheOriginalsSettingsUnderAnIdentityOfItsOwn()
    {
        string wall = Write("wall.png");
        AssetDatabase database = AssetDatabase.Open(_root);
        var nearest = new ImportSettings(ImportAxes.AsFile, ImportColor.Linear, ImportFilter.Point, ImportWrap.Default);
        Assert.True(database.Set("wall.png", nearest));

        string copy = Write("wall 1.png");
        Assert.Null(AssetDatabase.CopySidecar(wall, copy));

        database.Refresh();
        Assert.Empty(database.Notes);
        Assert.Equal(2, database.Count);
        Assert.True(database.IdOf("wall 1.png").Known);
        Assert.NotEqual(database.IdOf("wall.png"), database.IdOf("wall 1.png"));
        Assert.Equal(nearest, database.SettingsOf("wall 1.png"));
    }

    /// <summary>
    /// A file with no sidecar gives its copy none, which is given an identity when the project is next
    /// read; one from a later build, or one that cannot be read, gives none and says why.
    /// </summary>
    [Fact]
    public void ACopyOfAFileWithNoSidecarToGiveHasNone()
    {
        string bare = Write("bare.png");
        Assert.Null(AssetDatabase.CopySidecar(bare, Write("bare 1.png")));
        Assert.False(File.Exists(Path.Combine(_root, "bare 1.png.abyss")));

        string later = Write("later.png");
        File.WriteAllText(later + AssetDatabase.Sidecar, "{ \"version\": 99, \"guid\": \"0123456789abcdef0123456789abcdef\" }");
        Assert.Equal(
            "later.png's sidecar is of version 99, and this build reads version 1 alone, so its copy was not given what it says",
            AssetDatabase.CopySidecar(later, Write("later 1.png")));
        Assert.False(File.Exists(Path.Combine(_root, "later 1.png.abyss")));

        string broken = Write("broken.png");
        File.WriteAllText(broken + AssetDatabase.Sidecar, "{ not json");
        Assert.StartsWith("broken.png's sidecar could not be read: ", AssetDatabase.CopySidecar(broken, Write("broken 1.png")), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_root, "broken 1.png.abyss")));
    }

    /// <summary>An identity reads and writes as thirty-two hex digits.</summary>
    [Fact]
    public void AnIdentityIsThirtyTwoHexDigits()
    {
        var id = new AssetGuid(Guid.Parse("0123456789abcdef0123456789abcdef"));

        Assert.Equal("0123456789abcdef0123456789abcdef", id.ToString());
        Assert.Equal(id, AssetGuid.Parse(id.ToString()));

        // Dashes are read too, because that is what somebody pasting a guid will produce.
        Assert.Equal(id, AssetGuid.Parse("01234567-89ab-cdef-0123-456789abcdef"));

        Assert.Equal(AssetGuid.None, AssetGuid.Parse("not a guid"));
        Assert.Equal(AssetGuid.None, AssetGuid.Parse(null));
        Assert.False(AssetGuid.None.Known);
    }

    /// <summary>
    /// A package's files are known too, by their path in it after its id, each given an identity in
    /// a sidecar in the package's folder; found on disk, written to and made addressable by that path;
    /// a package taken out takes its files with it, and a database with no root knows none.
    /// </summary>
    [Fact]
    public void APackagesFilesAreKnownByTheirPathInIt()
    {
        Write("models/pyramid.gltf");
        string package = Path.Combine(_root, "..", Path.GetFileName(_root) + "-acme");
        Directory.CreateDirectory(Path.Combine(package, "models", "rock"));
        File.WriteAllText(Path.Combine(package, "models", "rock.glb"), "x");
        File.WriteAllText(Path.Combine(package, "models", "rock", "moss.png"), "x");

        try
        {
            AssetDatabase database = AssetDatabase.Open(_root);
            Assert.True(database.UsePackages([("acme.demo", package), ("Not An Id", package)]));
            Assert.False(database.UsePackages([("acme.demo", package)]), "the same packages");
            database.Refresh();

            Assert.Equal(3, database.Count);
            AssetGuid rock = database.IdOf("acme.demo://models/rock.glb");
            Assert.True(rock.Known);
            Assert.Equal("acme.demo://models/rock.glb", database.PathOf(rock));
            Assert.True(File.Exists(Path.Combine(package, "models", "rock.glb.abyss")), "its sidecar in the package");
            Assert.Equal(Path.GetFullPath(Path.Combine(package, "models", "rock.glb")), database.FileOf("acme.demo://models/rock.glb#Mesh0"));
            Assert.Equal(Path.Combine(_root, "models", "pyramid.gltf"), database.FileOf("models/pyramid.gltf"));
            Assert.Null(database.FileOf("acme.other://models/rock.glb"));

            Assert.True(database.Set("acme.demo://models/rock/moss.png", new ImportSettings { Color = ImportColor.Linear }));
            Assert.True(database.SetAddress("acme.demo://models/rock", new AssetAddress("acme.demo://models/rock")));
            Assert.True(File.Exists(Path.Combine(package, "models", "rock.abyss")), "the folder's sidecar in the package");

            AssetDatabase again = AssetDatabase.Open(_root);
            again.UsePackages([("acme.demo", package)]);
            again.Refresh();
            Assert.Equal(rock, again.IdOf("acme.demo://models/rock.glb"));
            Assert.Equal(ImportColor.Linear, again.SettingsOf("acme.demo://models/rock/moss.png").Color);
            Assert.Equal("acme.demo://models/rock/moss.png", again.Addressed("acme.demo://models/rock/moss.png"));

            Assert.True(again.UsePackages([]));
            again.Refresh();
            Assert.Equal(1, again.Count);
            Assert.False(again.IdOf("acme.demo://models/rock.glb").Known);

            Assert.False(AssetDatabase.Empty.UsePackages([("acme.demo", package)]));
            Assert.Empty(AssetDatabase.Empty.Packages);
        }
        finally
        {
            Directory.Delete(package, recursive: true);
        }
    }

    /// <summary>
    /// A path is on the disk in its package's folder or under the root, as FileOf finds it; for a
    /// database with no root, where that finds none, it is the path as it is written.
    /// </summary>
    [Fact]
    public void APathIsOnDiskWhereFileOfFindsItOrAsItIsWritten()
    {
        string package = Path.Combine(_root, "..", Path.GetFileName(_root) + "-acme");
        Directory.CreateDirectory(package);

        try
        {
            AssetDatabase database = AssetDatabase.Open(_root);
            database.UsePackages([("acme.demo", package)]);
            Assert.Equal(Path.GetFullPath(Path.Combine(package, "models", "rock.glb")), database.OnDisk("acme.demo://models/rock.glb"));
            Assert.Equal(Path.Combine(_root, "models", "pyramid.gltf"), database.OnDisk("models/pyramid.gltf"));
            Assert.Equal(Path.Combine("models", "pyramid.gltf"), AssetDatabase.Empty.OnDisk("models/pyramid.gltf"));
        }
        finally
        {
            Directory.Delete(package, recursive: true);
        }
    }
}
