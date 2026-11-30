using System.Text.Json;

namespace Abyss.Core.Tests;

/// <summary>
/// An addressable file: its address and labels kept in its sidecar beside its identity, found by
/// address and by label, kept through a move and a change of how it is read, and not given to a
/// copy; and a pack's catalog, which lists the same for a built game.
/// </summary>
public sealed class AddressTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-address-{Guid.NewGuid():N}");

    public AddressTests() => Directory.CreateDirectory(_root);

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

    private JsonElement Sidecar(string relative)
    {
        using JsonDocument read = JsonDocument.Parse(File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(_root, relative))));
        return read.RootElement.Clone();
    }

    /// <summary>An address is any words but nothing, spaces round it, or the # that names a piece of a file.</summary>
    [Fact]
    public void AnAddressIsAnyWordsButAHash()
    {
        Assert.Null(AssetAddress.Problem("enemy"));
        Assert.Null(AssetAddress.Problem("prefabs/enemy.prefab"));
        Assert.Null(AssetAddress.Problem("Враг 2"));
        Assert.NotNull(AssetAddress.Problem(""));
        Assert.NotNull(AssetAddress.Problem("   "));
        Assert.NotNull(AssetAddress.Problem(" enemy"));
        Assert.NotNull(AssetAddress.Problem("enemy "));
        Assert.NotNull(AssetAddress.Problem("enemy#Mesh0"));
        Assert.Throws<ArgumentException>(() => new AssetAddress("a#b"));
    }

    /// <summary>Labels are trimmed, each kept once, in order; what is only spaces is none.</summary>
    [Fact]
    public void LabelsAreTrimmedOnceEachInOrder()
    {
        var address = new AssetAddress("enemy", ["wave2", " wave1 ", "wave2", "  ", "Boss"]);

        Assert.Equal(["Boss", "wave1", "wave2"], address.Labels);
        Assert.Equal(new AssetAddress("enemy", ["wave1", "Boss", "wave2"]), address);
        Assert.NotEqual(new AssetAddress("enemy", ["wave1"]), address);
        Assert.NotEqual(new AssetAddress("Enemy", address.Labels), address);
        Assert.Equal(new AssetAddress("enemy", ["wave2", "Boss", "wave1"]).GetHashCode(), address.GetHashCode());
        Assert.Equal("enemy [Boss, wave1, wave2]", address.ToString());
        Assert.Equal("enemy", new AssetAddress("enemy").ToString());
    }

    /// <summary>Simplify makes a path its name, its folders and extension taken off.</summary>
    [Fact]
    public void SimplifiedIsTheFilesName()
    {
        Assert.Equal("enemy", AssetAddress.Simplified("prefabs/enemy.prefab"));
        Assert.Equal("pyramid", AssetAddress.Simplified("models/pyramid.gltf#Mesh0/Primitive0"));
        Assert.Equal("stone", AssetAddress.Simplified("stone.png"));
        Assert.Equal(".hidden", AssetAddress.Simplified(".hidden"));
    }

    /// <summary>
    /// Ticked, a file's sidecar says its address and labels after the rest, and a scan reads them back;
    /// unticked, they are gone and the sidecar is the one it was.
    /// </summary>
    [Fact]
    public void AnAddressIsKeptInTheSidecar()
    {
        Write("prefabs/enemy.prefab");
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("prefabs/enemy.prefab");
        string before = File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(_root, "prefabs/enemy.prefab")));
        Assert.Null(database.AddressOf("prefabs/enemy.prefab"));

        Assert.True(database.SetAddress("prefabs/enemy.prefab", new AssetAddress("enemy", ["wave1", "Враги"])));

        JsonElement sidecar = Sidecar("prefabs/enemy.prefab");
        Assert.Equal(id.ToString(), sidecar.GetProperty("guid").GetString());
        Assert.Equal("enemy", sidecar.GetProperty("address").GetString());
        Assert.Equal(["wave1", "Враги"], sidecar.GetProperty("labels").EnumerateArray().Select(label => label.GetString()));
        Assert.Contains("Враги", File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(_root, "prefabs/enemy.prefab"))), StringComparison.Ordinal);

        AssetDatabase again = AssetDatabase.Open(_root);
        Assert.Equal(new AssetAddress("enemy", ["wave1", "Враги"]), again.AddressOf("prefabs/enemy.prefab"));
        Assert.Equal(id, again.IdOf("prefabs/enemy.prefab"));
        Assert.Empty(again.Notes);

        Assert.True(again.SetAddress("prefabs/enemy.prefab#Root", null));
        Assert.Null(again.AddressOf("prefabs/enemy.prefab"));
        Assert.Equal(before, File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(_root, "prefabs/enemy.prefab"))));
    }

    /// <summary>
    /// A sidecar the database wrote holds what it holds, a file's and a folder's; one something else
    /// wrote since does not, until it is read again; and one of a file it does not know never does.
    /// </summary>
    [Fact]
    public void ADatabaseKnowsASidecarItDidNotWrite()
    {
        Write("prefabs/enemy.prefab");
        Write("levels/first.scene");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.True(database.Holds("prefabs/enemy.prefab"));
        Assert.True(database.SetAddress("prefabs/enemy.prefab", new AssetAddress("enemy", ["wave1"])));
        Assert.True(database.Holds("prefabs/enemy.prefab"));
        Assert.True(database.SetAddress("levels", new AssetAddress("levels", [])));
        Assert.True(database.Holds("levels"));

        // A pull gives it another address.
        string sidecar = AssetDatabase.SidecarFor(Path.Combine(_root, "prefabs", "enemy.prefab"));
        File.WriteAllText(sidecar, File.ReadAllText(sidecar).Replace("\"enemy\"", "\"boss\"", StringComparison.Ordinal));
        Assert.False(database.Holds("prefabs/enemy.prefab"));
        Assert.True(database.Holds("levels"));

        database.Refresh();
        Assert.Equal("boss", database.AddressOf("prefabs/enemy.prefab")!.Address);
        Assert.True(database.Holds("prefabs/enemy.prefab"));
        Assert.False(database.Holds("prefabs/nothing.prefab"));
    }

    /// <summary>An address with no labels writes none, and a file nothing ticked writes no address.</summary>
    [Fact]
    public void NoLabelsWriteNone()
    {
        Write("models/rock.gltf");
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.False(Sidecar("models/rock.gltf").TryGetProperty("address", out _));

        database.SetAddress("models/rock.gltf", new AssetAddress("models/rock.gltf"));

        JsonElement sidecar = Sidecar("models/rock.gltf");
        Assert.Equal("models/rock.gltf", sidecar.GetProperty("address").GetString());
        Assert.False(sidecar.TryGetProperty("labels", out _));
    }

    /// <summary>How a file is read and what it is loaded by are written together, neither losing the other.</summary>
    [Fact]
    public void SettingsAndAnAddressKeepEachOther()
    {
        Write("textures/stone.png");
        AssetDatabase database = AssetDatabase.Open(_root);
        var settings = ImportSettings.NothingSaid with { Filter = ImportFilter.Point };

        database.SetAddress("textures/stone.png", new AssetAddress("stone", ["ground"]));
        database.Set("textures/stone.png", settings);

        AssetDatabase again = AssetDatabase.Open(_root);
        Assert.Equal(new AssetAddress("stone", ["ground"]), again.AddressOf("textures/stone.png"));
        Assert.Equal(ImportFilter.Point, again.SettingsOf("textures/stone.png").Filter);

        again.SetAddress("textures/stone.png", new AssetAddress("rock"));
        Assert.Equal(ImportFilter.Point, AssetDatabase.Open(_root).SettingsOf("textures/stone.png").Filter);
    }

    /// <summary>A file moved with its sidecar keeps its address, and is found by it where it is now.</summary>
    [Fact]
    public void AMovedFileKeepsItsAddress()
    {
        string file = Write("prefabs/enemy.prefab");
        AssetDatabase database = AssetDatabase.Open(_root);
        database.SetAddress("prefabs/enemy.prefab", new AssetAddress("enemy", ["wave1"]));
        int version = database.AddressVersion;

        Directory.CreateDirectory(Path.Combine(_root, "enemies"));
        File.Move(file, Path.Combine(_root, "enemies", "enemy.prefab"));
        File.Move(AssetDatabase.SidecarFor(file), AssetDatabase.SidecarFor(Path.Combine(_root, "enemies", "enemy.prefab")));
        database.Refresh();

        Assert.Equal("enemies/enemy.prefab", database.Addressed("enemy"));
        Assert.Equal(["enemies/enemy.prefab"], database.Labeled("wave1"));
        Assert.True(database.AddressVersion > version, "a scan is a change of addresses");
    }

    /// <summary>
    /// A file is found by its address, matched exactly; where two have one, by the first of their
    /// paths, and both are listed; a label finds every file with it, in order of their paths.
    /// </summary>
    [Fact]
    public void AnAddressAndALabelFindTheirFiles()
    {
        Write("prefabs/b.prefab");
        Write("prefabs/a.prefab");
        Write("textures/a.png");
        Write("textures/b.png");
        AssetDatabase database = AssetDatabase.Open(_root);

        int version = database.AddressVersion;
        database.SetAddress("prefabs/b.prefab", new AssetAddress("thing", ["wave1", "red"]));
        Assert.Equal(version + 1, database.AddressVersion);
        database.SetAddress("prefabs/a.prefab", new AssetAddress("thing", ["wave1"]));
        database.SetAddress("textures/b.png", new AssetAddress("b", ["wave1"]));

        Assert.Equal("prefabs/a.prefab", database.Addressed("thing"));
        Assert.Null(database.Addressed("Thing"));
        Assert.Null(database.Addressed("textures/a.png"));
        Assert.True(database.Repeated("thing"));
        Assert.False(database.Repeated("b"));

        Assert.Equal(["prefabs/a.prefab", "prefabs/b.prefab", "textures/b.png"], database.Labeled("wave1"));
        Assert.Equal(["prefabs/b.prefab"], database.Labeled("red"));
        Assert.Empty(database.Labeled("Red"));
        Assert.Equal(["red", "wave1"], database.Labels);
        Assert.Equal(["prefabs/a.prefab", "prefabs/b.prefab", "textures/b.png"], database.Addresses.Select(held => held.Path));

        // The first by path goes, and the other is found.
        database.SetAddress("prefabs/a.prefab", null);
        Assert.Equal("prefabs/b.prefab", database.Addressed("thing"));
        Assert.False(database.Repeated("thing"));
    }

    /// <summary>A copy of a file keeps how it is read and not its address: it is not addressable until ticked.</summary>
    [Fact]
    public void ACopyIsNotAddressable()
    {
        string file = Write("prefabs/enemy.prefab");
        AssetDatabase database = AssetDatabase.Open(_root);
        database.SetAddress("prefabs/enemy.prefab", new AssetAddress("enemy", ["wave1"]));
        database.Set("prefabs/enemy.prefab", ImportSettings.NothingSaid with { Filter = ImportFilter.Point });

        string copy = Path.Combine(_root, "prefabs", "enemy 1.prefab");
        File.Copy(file, copy);
        Assert.Null(AssetDatabase.CopySidecar(file, copy));
        database.Refresh();

        Assert.Null(database.AddressOf("prefabs/enemy 1.prefab"));
        Assert.Equal(ImportFilter.Point, database.SettingsOf("prefabs/enemy 1.prefab").Filter);
        Assert.Equal("prefabs/enemy.prefab", database.Addressed("enemy"));
    }

    /// <summary>
    /// A file and its sidecar copied outside the editor carry one identity: the one given a new one is
    /// the copy, and is not addressable either.
    /// </summary>
    [Fact]
    public void ACopyGivenANewIdentityIsNotAddressable()
    {
        string file = Write("a.prefab");
        AssetDatabase database = AssetDatabase.Open(_root);
        database.SetAddress("a.prefab", new AssetAddress("thing"));
        File.Copy(file, Path.Combine(_root, "b.prefab"));
        File.Copy(AssetDatabase.SidecarFor(file), AssetDatabase.SidecarFor(Path.Combine(_root, "b.prefab")));

        AssetDatabase again = AssetDatabase.Open(_root);

        Assert.NotEqual(again.IdOf("a.prefab"), again.IdOf("b.prefab"));
        Assert.Single(again.Addresses);
        Assert.False(again.Repeated("thing"));
        string kept = again.Addressed("thing")!;
        string other = kept == "a.prefab" ? "b.prefab" : "a.prefab";
        Assert.False(Sidecar(other).TryGetProperty("address", out _), "its sidecar was written again without it");
    }

    /// <summary>
    /// A file and its sidecar copied beside the original while the editor runs, the copy named so it is found
    /// first: the original keeps its identity and its address, which the database knew it by, and the copy is
    /// given a new one, which is said.
    /// </summary>
    [Fact]
    public void ACopyFoundFirstDoesNotTakeTheIdentityTheOriginalHad()
    {
        string file = Write("enemy.prefab");
        AssetDatabase database = AssetDatabase.Open(_root);
        database.SetAddress("enemy.prefab", new AssetAddress("enemy"));
        AssetGuid id = database.IdOf("enemy.prefab");
        string copy = Copy(file, "a copy of enemy.prefab");

        // Older than the original, as a copy that keeps its file's times is: only what the database knew
        // tells them apart.
        foreach (string made in new[] { copy, AssetDatabase.SidecarFor(copy) })
        {
            File.SetCreationTimeUtc(made, DateTime.UtcNow.AddHours(-2));
        }

        database.Refresh();

        Assert.Equal(id, database.IdOf("enemy.prefab"));
        Assert.NotEqual(id, database.IdOf("a copy of enemy.prefab"));
        Assert.Equal("enemy.prefab", database.Addressed("enemy"));
        Assert.Contains(database.Notes, note => note.Contains("'a copy of enemy.prefab' has the same id as 'enemy.prefab'", StringComparison.Ordinal));
    }

    /// <summary>
    /// The same copy made while the editor was closed, so the database knows neither: the one made first,
    /// the original, keeps the identity and the address.
    /// </summary>
    [Fact]
    public void TheFileMadeFirstKeepsTheIdentityACopyShares()
    {
        string file = Write("enemy.prefab");
        AssetDatabase.Open(_root).SetAddress("enemy.prefab", new AssetAddress("enemy"));
        AssetGuid id = AssetDatabase.Open(_root).IdOf("enemy.prefab");
        foreach (string made in new[] { file, AssetDatabase.SidecarFor(file) })
        {
            File.SetCreationTimeUtc(made, DateTime.UtcNow.AddHours(-1));
        }

        // A file system that keeps no creation time a program can set leaves nothing to compare.
        if (File.GetCreationTimeUtc(file) > DateTime.UtcNow.AddMinutes(-30))
        {
            return;
        }

        Copy(file, "a copy of enemy.prefab");
        AssetDatabase again = AssetDatabase.Open(_root);

        Assert.Equal(id, again.IdOf("enemy.prefab"));
        Assert.NotEqual(id, again.IdOf("a copy of enemy.prefab"));
        Assert.Equal("enemy.prefab", again.Addressed("enemy"));
    }

    /// <summary>
    /// When a file was made is its file system's, read through the engine, which reads a Linux file's birth time .NET
    /// does not, and a Mac's copy's time though it is a clone with its original's birth time; a copy is made later than
    /// its original, though it keeps the original's last write. A file that is not there was made never.
    /// </summary>
    [Fact]
    public void WhenAFileWasMadeIsItsFileSystems()
    {
        string file = Write("enemy.prefab");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
        Thread.Sleep(20);
        string copy = Path.Combine(_root, "a copy of enemy.prefab");
        File.Copy(file, copy);
        File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(file));

        Assert.Equal(Abyss.Native.AbyssStatus.Ok, Abyss.Native.AbyssFfi.abyss_file_made(file, out long original, out byte found));
        Assert.Equal(1, found);
        Assert.InRange(DateTime.UnixEpoch.AddTicks(original / 100), DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(Abyss.Native.AbyssStatus.Ok, Abyss.Native.AbyssFfi.abyss_file_made(copy, out long copied, out _));
        Assert.True(copied > original, $"the copy was made at {copied}, its original at {original}");

        Assert.Equal(Abyss.Native.AbyssStatus.Ok, Abyss.Native.AbyssFfi.abyss_file_made(Path.Combine(_root, "nothing here"), out _, out byte none));
        Assert.Equal(0, none);
    }

    /// <summary>Copies a file and its sidecar beside it, as a file manager does, and says where the copy is.</summary>
    private string Copy(string file, string name)
    {
        string copy = Path.Combine(_root, name);
        File.Copy(file, copy);
        File.Copy(AssetDatabase.SidecarFor(file), AssetDatabase.SidecarFor(copy));
        return copy;
    }

    /// <summary>
    /// An address that cannot be used is a note and the file is not addressable; a label that is not
    /// a word is left out, and labels that are not a list are none - each said.
    /// </summary>
    [Fact]
    public void AnAddressThatCannotBeUsedIsANote()
    {
        Write("a.prefab");
        Write("b.prefab");
        Write("c.prefab");
        Write("d.prefab");
        AssetDatabase database = AssetDatabase.Open(_root);

        void Say(string file, string json)
        {
            string guid = database.IdOf(file).ToString();
            File.WriteAllText(AssetDatabase.SidecarFor(Path.Combine(_root, file)), $$"""{ "version": 1, "guid": "{{guid}}", {{json}} }""");
        }

        Say("a.prefab", "\"address\": \"a#b\"");
        Say("b.prefab", "\"address\": 4");
        Say("c.prefab", "\"address\": \"c\", \"labels\": [\"one\", 2, \"\"]");
        Say("d.prefab", "\"address\": \"d\", \"labels\": \"one\"");

        AssetDatabase again = AssetDatabase.Open(_root);

        Assert.Null(again.AddressOf("a.prefab"));
        Assert.Null(again.AddressOf("b.prefab"));
        Assert.Equal(new AssetAddress("c", ["one"]), again.AddressOf("c.prefab"));
        Assert.Equal(new AssetAddress("d"), again.AddressOf("d.prefab"));
        Assert.Contains(again.Notes, note => note.Contains("'a.prefab' has an address of \"a#b\"", StringComparison.Ordinal));
        Assert.Contains(again.Notes, note => note.Contains("'b.prefab' has an address of 4", StringComparison.Ordinal));
        Assert.Contains(again.Notes, note => note.Contains("'c.prefab' has a label of 2", StringComparison.Ordinal));
        Assert.Contains(again.Notes, note => note.Contains("'c.prefab' has a label of \"\"", StringComparison.Ordinal));
        Assert.Contains(again.Notes, note => note.Contains("'d.prefab' has labels of \"one\"", StringComparison.Ordinal));
        Assert.All("abcd", letter => Assert.True(again.IdOf($"{letter}.prefab").Known));
    }

    /// <summary>A sidecar with no usable identity is given one, and keeps its address beside it.</summary>
    [Fact]
    public void ANewIdentityKeepsTheAddress()
    {
        string file = Write("a.prefab");
        File.WriteAllText(AssetDatabase.SidecarFor(file), """{ "version": 1, "address": "thing", "labels": ["one"] }""");

        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.True(database.IdOf("a.prefab").Known);
        Assert.Equal(new AssetAddress("thing", ["one"]), database.AddressOf("a.prefab"));
        Assert.Equal("thing", Sidecar("a.prefab").GetProperty("address").GetString());
    }

    /// <summary>What is not in the project, or a project with no folder, is given no address.</summary>
    [Fact]
    public void NoFileNoAddress()
    {
        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.False(database.SetAddress("nothing.prefab", new AssetAddress("nothing")));
        Assert.Contains(database.Notes, note => note.Contains("'nothing.prefab' is not in the project", StringComparison.Ordinal));
        Assert.False(AssetDatabase.Empty.SetAddress("a.prefab", new AssetAddress("a")));
        Assert.Null(AssetDatabase.Empty.Addressed("a"));
    }

    /// <summary>
    /// A catalog lists what a pack holds by path and identity, and each addressable one's address and
    /// labels: written as words and read back the same, narrowed to what a pack was given, and asked
    /// as the editor's files are.
    /// </summary>
    [Fact]
    public void ACatalogListsAndFindsAsTheFilesDo()
    {
        Write("prefabs/enemy.prefab");
        Write("prefabs/boss.prefab");
        Write("textures/stone.png");
        Write("notes.txt");
        AssetDatabase database = AssetDatabase.Open(_root);
        database.SetAddress("prefabs/enemy.prefab", new AssetAddress("enemy", ["wave1", "Враги"]));
        database.SetAddress("textures/stone.png", new AssetAddress("stone", ["wave1"]));
        AssetGuid boss = database.IdOf("prefabs/boss.prefab");

        AssetCatalog catalog = AssetCatalog.Of(database, database.Files.Select(file => file.Path));
        Assert.Equal(["notes.txt", "prefabs/boss.prefab", "prefabs/enemy.prefab", "textures/stone.png"], catalog.Entries.Select(entry => entry.Path));

        string json = catalog.ToJson();
        Assert.Contains("\"abyssCatalog\": 1", json, StringComparison.Ordinal);
        Assert.Contains("Враги", json, StringComparison.Ordinal);
        AssetCatalog read = AssetCatalog.Parse(json);

        Assert.Equal(catalog.Entries, read.Entries);
        Assert.Equal("prefabs/enemy.prefab", read.Addressed("enemy"));
        Assert.Null(read.Addressed("prefabs/boss.prefab"));
        Assert.Equal("prefabs/boss.prefab", read.PathOf(boss));
        Assert.Null(read.PathOf(new AssetGuid(Guid.NewGuid())));
        Assert.Equal(["prefabs/enemy.prefab", "textures/stone.png"], read.Labeled("wave1"));
        Assert.Equal(["prefabs/enemy.prefab"], read.Labeled("Враги"));

        AssetCatalog held = read.Holding(new HashSet<string>(["prefabs/enemy.prefab", "prefabs/boss.prefab"], StringComparer.OrdinalIgnoreCase));
        Assert.Equal(["prefabs/boss.prefab", "prefabs/enemy.prefab"], held.Entries.Select(entry => entry.Path));
        Assert.Null(held.Addressed("stone"));
    }

    /// <summary>A catalog from a later build is refused, as are words that are none; an empty one finds nothing.</summary>
    [Fact]
    public void ACatalogThisBuildCannotReadIsRefused()
    {
        Assert.Throws<FormatException>(() => AssetCatalog.Parse("""{ "abyssCatalog": 2, "assets": [] }"""));
        Assert.Throws<FormatException>(() => AssetCatalog.Parse("""{ "assets": [] }"""));
        Assert.Throws<FormatException>(() => AssetCatalog.Parse("""{ "abyssCatalog": 1, "assets": [ { "id": "x" } ] }"""));
        Assert.Throws<FormatException>(() => AssetCatalog.Parse("{ "));

        AssetCatalog odd = AssetCatalog.Parse("""{ "abyssCatalog": 1, "assets": [ { "path": "a.prefab", "address": "a#b", "labels": ["x"] }, { "path": "b.prefab", "address": "b", "labels": ["x", 3] } ] }""");
        Assert.Null(odd.Entries[0].Address);
        Assert.False(odd.Entries[0].Id.Known);
        Assert.Equal(new AssetAddress("b", ["x"]), odd.Entries[1].Address);
        Assert.Empty(AssetCatalog.Empty.Entries);
        Assert.Null(AssetCatalog.Empty.Addressed("b"));
    }
}
