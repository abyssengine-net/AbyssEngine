using Abyss.Core;

namespace Abyss.Tooling.Tests;

/// <summary>
/// A game's copy of a package changed to another version: each file compared three ways - what it
/// was installed as, what it is, what the version has - the version's taken where only it changed
/// one, and one both changed the person's to settle; what is ticked taken, what is not kept, the
/// person's versions of those taken over their own into the trash; what the version needs and
/// what needs it said; all of it, or nothing.
/// </summary>
public sealed class PackageUpdateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-update-" + Guid.NewGuid().ToString("N"));

    public PackageUpdateTests()
    {
        Made("acme.rocks", "1.0.0", new()
        {
            ["assets/models/rock.glb"] = "rock",
            ["assets/old/relic.png"] = "relic",
            ["assets/textures/old.png"] = "old",
            ["shaders/noise.wgsl"] = "noise",
            ["scripts/Rock.cs"] = "rock code",
            ["scripts/Kept.cs"] = "kept",
            ["scripts/Gone.cs"] = "gone",
            ["scripts/Changed.cs"] = "changed",
        });
        Made("acme.rocks", "1.1.0", new()
        {
            ["assets/models/rock.glb"] = "rock 2",
            ["assets/textures/moss.png"] = "moss",
            ["shaders/noise.wgsl"] = "noise 2",
            ["scripts/Rock.cs"] = "rock code",
            ["scripts/Kept.cs"] = "kept",
            ["scripts/Gone.cs"] = "gone 2",
            ["scripts/Changed.cs"] = "changed 2",
            ["scripts/Both.cs"] = "theirs",
        });
        Registry.Install("acme.rocks", "1.0.0", Home);

        // The person's own: one only they changed, one both did, one they deleted the version
        // changes, one they made where the version makes one, and one of theirs alone.
        Write("game/packages/acme.rocks/scripts/Kept.cs", "kept, mine");
        Write("game/packages/acme.rocks/shaders/noise.wgsl", "noise, mine");
        File.Delete(Path.Combine(Package, "scripts", "Gone.cs"));
        Write("game/packages/acme.rocks/scripts/Both.cs", "mine");
        Write("game/packages/acme.rocks/scripts/Extra.cs", "extra");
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

    /// <summary>A version of a package made in a folder of its own and exported into the registry.</summary>
    private void Made(string id, string version, Dictionary<string, string> files, string fields = "")
    {
        string at = $"made/{id}-{version}";
        Write($"{at}/package.json", $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "0.0.1"{{(fields.Length > 0 ? ", " + fields : "")}} }""");
        foreach ((string path, string text) in files)
        {
            Write($"{at}/{path}", text);
        }

        // Each made long ago, as an archive's files may have been: the archive keeps when.
        foreach (string file in Directory.EnumerateFiles(Path.Combine(_root, at), "*", SearchOption.AllDirectories))
        {
            File.SetLastWriteTimeUtc(file, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }

        Registry.Export(Path.Combine(_root, at), version);
    }

    private string Read(string path) => File.ReadAllText(Path.Combine(Package, path.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// Each file the version changes, as the version changes it and as the person did: one only the
    /// version changed taken as it is, one both did a conflict; the manifest always taken; and the
    /// person's own the version leaves as they are, kept and not asked of.
    /// </summary>
    [Fact]
    public void AnUpdateIsPlannedThreeWays()
    {
        PackageUpdate plan = Registry.PlanUpdate("acme.rocks", "1.1.0", Home);

        Assert.Equal(("acme.rocks", "1.0.0", "1.1.0"), (plan.Id, plan.From, plan.To));
        Assert.Equal(
            [
                new UpdateFile("assets/models/rock.glb", UpdateKind.Updated, YoursKind.Untouched, false),
                new UpdateFile("assets/old/relic.png", UpdateKind.Deleted, YoursKind.Untouched, false),
                new UpdateFile("assets/textures/moss.png", UpdateKind.New, YoursKind.Untouched, false),
                new UpdateFile("assets/textures/old.png", UpdateKind.Deleted, YoursKind.Untouched, false),
                new UpdateFile("package.json", UpdateKind.Updated, YoursKind.Untouched, true),
                new UpdateFile("scripts/Both.cs", UpdateKind.New, YoursKind.Added, false),
                new UpdateFile("scripts/Changed.cs", UpdateKind.Updated, YoursKind.Untouched, false),
                new UpdateFile("scripts/Gone.cs", UpdateKind.Updated, YoursKind.Deleted, false),
                new UpdateFile("shaders/noise.wgsl", UpdateKind.Updated, YoursKind.Changed, false),
            ],
            plan.Files);
        Assert.Equal(["scripts/Extra.cs", "scripts/Kept.cs"], plan.Kept);
        Assert.Empty(plan.Problems);
        Assert.Empty(plan.Warnings);

        // Installed now, not when the archive's files were made: what is known changed is known by
        // when a file was written.
        Assert.True(File.GetLastWriteTimeUtc(Path.Combine(Package, "scripts", "Rock.cs")).Year > 2001);

        // Back to the version it has is nothing but what the person did, and a copy keeping no
        // original has every file it and the version differ on its own to settle.
        Assert.DoesNotContain(Registry.PlanUpdate("acme.rocks", "1.0.0", Home).Files, file => !file.Conflict && !file.Locked);
        File.Delete(Path.Combine(Package, PackageFiles.FileName));
        // A file it never had, or that it deleted, is new to it as far as it knows.
        Assert.All(Registry.PlanUpdate("acme.rocks", "1.1.0", Home).Files.Where(file => file.Path is not ("assets/textures/moss.png" or "scripts/Gone.cs")), file => Assert.True(file.Conflict, file.Path));
    }

    /// <summary>
    /// What is ticked is taken - written as the version has it, or taken out with the folder it was
    /// alone in - the manifest whether ticked or not, and what is not is kept; the person's versions
    /// of those taken over their own go to the trash; and the version's hashes are kept as the
    /// copy's original, so what the person kept is their change of it.
    /// </summary>
    [Fact]
    public void WhatIsTickedIsTakenAndTheRestKept()
    {
        var trashed = new List<string>();
        string trash = Path.Combine(_root, "trash");
        HashSet<string> take = ["assets/models/rock.glb", "assets/old/relic.png", "assets/textures/moss.png", "assets/textures/old.png", "scripts/Changed.cs", "scripts/Both.cs"];

        UpdateDone done = Registry.Update("acme.rocks", "1.1.0", Home, take, path =>
        {
            Directory.CreateDirectory(trash);
            Directory.Move(path, Path.Combine(trash, Path.GetFileName(path)));
            trashed.Add(Path.GetFileName(path));
        });

        Assert.Equal(new UpdateDone(7, 4, 1), done);
        Assert.False(Directory.Exists(Path.Combine(Package, "assets", "old")), "the folder its file was alone in is gone with it");
        Assert.Equal(["acme.rocks"], trashed);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(trash, "acme.rocks", "scripts", "Both.cs")));
        Assert.Equal(("rock 2", "moss", "changed 2", "theirs"), (Read("assets/models/rock.glb"), Read("assets/textures/moss.png"), Read("scripts/Changed.cs"), Read("scripts/Both.cs")));
        Assert.False(File.Exists(Path.Combine(Package, "assets", "textures", "old.png")));
        Assert.Equal("1.1.0", PackageManifest.Read(Package).Version);
        Assert.Equal(("noise, mine", "kept, mine", "extra"), (Read("shaders/noise.wgsl"), Read("scripts/Kept.cs"), Read("scripts/Extra.cs")));
        Assert.False(File.Exists(Path.Combine(Package, "scripts", "Gone.cs")), "its deletion kept");

        PackageChanges changes = PackageFiles.ChangesOf(Package)!;
        Assert.Equal(["scripts/Kept.cs", "shaders/noise.wgsl"], changes.Changed.Order(StringComparer.Ordinal));
        Assert.Equal(["scripts/Extra.cs"], changes.Added);
        Assert.Equal(["scripts/Gone.cs"], changes.Gone);
        Assert.False(Directory.EnumerateFileSystemEntries(Path.Combine(Home, "obj", "updating")).Any(), "nothing is left aside");

        // And back: the version's own taken out again, the folder it made with it.
        Registry.Update("acme.rocks", "1.0.0", Home, Registry.PlanUpdate("acme.rocks", "1.0.0", Home).Files.Select(file => file.Path).ToHashSet(), _ => { });
        Assert.Equal("1.0.0", PackageManifest.Read(Package).Version);
        Assert.Equal(("rock", "old", "relic"), (Read("assets/models/rock.glb"), Read("assets/textures/old.png"), Read("assets/old/relic.png")));
        Assert.False(File.Exists(Path.Combine(Package, "assets", "textures", "moss.png")));
    }

    /// <summary>
    /// A version needing a package the game has not, or has too old, cannot be taken, saying which;
    /// one a package of the game's needs at versions it is not is said; one the game has not, or the
    /// registry has not, is refused; and one the trash will not take the person's versions for is as
    /// it was.
    /// </summary>
    [Fact]
    public void WhatCannotBeUpdatedIsSaid()
    {
        Made("acme.math", "1.0.0", new() { ["scripts/Vector.cs"] = "vector" });
        Made("acme.pile", "1.0.0", new() { ["scripts/Pile.cs"] = "pile" }, """ "dependencies": { "acme.rocks": "^1.0.0" } """);
        Made("acme.rocks", "2.0.0", new() { ["scripts/Rock.cs"] = "rock code 2" }, """ "dependencies": { "acme.math": "^1.2.0" } """);
        Registry.Install("acme.pile", "1.0.0", Home);

        PackageUpdate plan = Registry.PlanUpdate("acme.rocks", "2.0.0", Home);
        Assert.Equal(["2.0.0 needs acme.math ^1.2.0, which the game has not: install it first"], plan.Problems);
        Assert.Equal(["acme.pile needs acme.rocks ^1.0.0, which 2.0.0 is not"], plan.Warnings);
        Assert.Equal(plan.Problems[0], Assert.Throws<InvalidOperationException>(() => Registry.Update("acme.rocks", "2.0.0", Home, new HashSet<string>(), _ => { })).Message);

        Registry.Install("acme.math", "1.0.0", Home);
        Assert.Equal(["2.0.0 needs acme.math ^1.2.0, and the game has 1.0.0: update it first"], Registry.PlanUpdate("acme.rocks", "2.0.0", Home).Problems);

        Assert.Equal("the game has no acme.none", Assert.Throws<InvalidOperationException>(() => Registry.PlanUpdate("acme.none", "1.0.0", Home)).Message);
        Assert.Equal("the registry has no acme.rocks 9.0.0", Assert.Throws<InvalidOperationException>(() => Registry.PlanUpdate("acme.rocks", "9.0.0", Home)).Message);

        string before = Read("scripts/Both.cs");
        Assert.Equal(
            "no trash on this drive",
            Assert.Throws<IOException>(() => Registry.Update("acme.rocks", "1.1.0", Home, new HashSet<string> { "scripts/Both.cs" }, _ => throw new IOException("no trash on this drive"))).Message);
        Assert.Equal((before, "1.0.0"), (Read("scripts/Both.cs"), PackageManifest.Read(Package).Version));
    }

    /// <summary>
    /// One a file of which another program holds is not touched, the file said and the person's
    /// versions not trashed. Windows, where a file held that way cannot be written.
    /// </summary>
    [Fact]
    public void AnUpdateWithAFileHeldIsNotDone()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string rock = Path.Combine(Package, "assets", "models", "rock.glb");
        var trashed = new List<string>();
        PackageHeldException held;
        using (File.Open(rock, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            held = Assert.Throws<PackageHeldException>(() => Registry.Update("acme.rocks", "1.1.0", Home, new HashSet<string> { "assets/models/rock.glb", "scripts/Both.cs" }, trashed.Add));
        }

        Assert.Equal(rock, held.Path);
        Assert.Empty(trashed);
        Assert.Equal(("rock", "mine", "1.0.0"), (Read("assets/models/rock.glb"), Read("scripts/Both.cs"), PackageManifest.Read(Package).Version));
    }
}
