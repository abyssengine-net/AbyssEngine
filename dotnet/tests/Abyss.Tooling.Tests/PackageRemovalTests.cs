using Abyss.Core;

namespace Abyss.Tooling.Tests;

/// <summary>
/// A game's package removed: what uses it found first - a file naming its files or components, a
/// package needing it, a script naming its namespace - and then the package taken out whole, into
/// the trash; held by a program watching it, all the same; held by one sharing a file with nobody,
/// not at all.
/// </summary>
public sealed class PackageRemovalTests : IDisposable
{
    private const string Rock = "9252773330924c3fa2a8406626ded656";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-removal-" + Guid.NewGuid().ToString("N"));

    public PackageRemovalTests()
    {
        Write("game/Game.csproj", "<Project />");
        Write("game/packages/acme.demo/package.json", """{ "abyssPackage": 1, "id": "acme.demo", "version": "1.0.0" }""");
        Write("game/packages/acme.demo/assets/models/rock.glb", "rock");
        Write("game/packages/acme.demo/assets/models/rock.glb.abyss", $$"""{ "version": 1, "guid": "{{Rock}}" }""");
        Write("game/packages/acme.demo/assets/scenes/self.scene", """{ "path": "acme.demo://models/rock.glb", "components": { "Acme.Demo.Spin": {} } }""");
        Write("game/packages/acme.demo/shaders/noise.wgsl", "fn noise() {}");
        Write("game/packages/acme.demo/scripts/Spin.cs", "namespace Acme.Demo;");
        Write("game/obj/packages/acme.demo/Acme.Demo.csproj", "<Project />");
    }

    private string Home => Path.Combine(_root, "game");

    private string Package => Path.Combine(Home, "packages", "acme.demo");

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

    private string Write(string path, string text = "x")
    {
        string full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    /// <summary>Every file under a folder, by path in it, with what it holds.</summary>
    private static Dictionary<string, string> Contents(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(file => Path.GetRelativePath(folder, file).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);

    /// <summary>A trash as the platform's is: the folder moved whole into it, which a folder held inside cannot be.</summary>
    private Action<string> Trash(List<string> into) => path =>
    {
        string trash = Path.Combine(_root, "trash", into.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(trash);
        Directory.Move(path, Path.Combine(trash, Path.GetFileName(path)));
        into.Add(Path.Combine(trash, Path.GetFileName(path)));
    };

    /// <summary>
    /// What uses a package is each file outside it naming one of its files - by path or by identity
    /// alone - or one of its components in full, each package needing it, and each script naming
    /// its namespace, the game's and its other packages'; not a name it only starts, not what it
    /// says of itself, and not a build's.
    /// </summary>
    [Fact]
    public void WhatUsesAPackageIsFound()
    {
        Write("game/assets/scenes/by-path.scene", """{ "assets": [{ "path": "acme.demo://models/rock.glb" }] }""");
        Write("game/assets/scenes/by-id.scene", $$"""{ "assets": [{ "guid": "{{Rock.ToUpperInvariant()}}" }] }""");
        Write("game/assets/prefabs/spinner.prefab", """{ "components": { "Acme.Demo.Spin": {} } }""");
        Write("game/assets/scenes/near.scene", """{ "path": "acme.demolition://rock.glb", "components": { "Acme.Demolition.Blast": {}, "Other.Acme.Demo.Spin": {} } }""");
        Write("game/assets/textures/rock.png", $"acme.demo:// {Rock}");
        Write("game/settings/build.json", $$"""{ "scenes": ["{{Rock}}"] }""");
        Write("game/Program.cs", "using Acme.Demo;");
        Write("game/scripts/Player.cs", "class Player { Acme.Demo.Spin spin; }");
        Write("game/scripts/Blast.cs", "using Acme.Demolition;");
        Write("game/obj/Generated.cs", "using Acme.Demo;");
        Write("game/packages/acme.trees/package.json", """{ "abyssPackage": 1, "id": "acme.trees", "version": "1.0.0", "dependencies": { "acme.demo": "^1.0.0" } }""");
        Write("game/packages/acme.trees/assets/materials/bark.mat", """{ "shader": "acme.demo://shaders/noise.wgsl" }""");
        Write("game/packages/acme.trees/scripts/Tree.cs", "using Acme.Demo;");
        Write("game/packages/acme.rocks/package.json", """{ "abyssPackage": 1, "id": "acme.rocks", "version": "1.0.0" }""");

        PackageUsers users = PackageRemoval.UsersOf(Home, "acme.demo");

        Assert.Equal(["assets/prefabs/spinner.prefab", "assets/scenes/by-id.scene", "assets/scenes/by-path.scene", "packages/acme.trees/assets/materials/bark.mat", "settings/build.json"], users.Files);
        Assert.Equal(["acme.trees"], users.Packages);
        Assert.Equal(["Program.cs", "packages/acme.trees/scripts/Tree.cs", "scripts/Player.cs"], users.Scripts);
        Assert.True(users.Any);

        Assert.False(PackageRemoval.UsersOf(Home, "acme.rocks").Any);
        Assert.Throws<InvalidOperationException>(() => PackageRemoval.UsersOf(Home, "acme.none"));
    }

    /// <summary>
    /// A crate whose manifest names a package's crate uses the package: the game's and another
    /// package's, by its name as a key, by the table of it, or as the package a key of another name
    /// stands for, a platform's or a test's dependency as much as its own; not one naming a crate
    /// whose name it only starts, nor a feature of its name, nor the package's own.
    /// </summary>
    [Fact]
    public void ACrateNamingAPackagesCrateUsesIt()
    {
        Write("game/packages/acme.demo/rust/Cargo.toml", "[lib]\nname = \"acme_demo_lib\"\n\n[package]\nname = \"acme-demo\"\nversion = \"1.0.0\"\n\n[dependencies]\nacme-demo-core = { workspace = true }\n");
        Write("game/rust/Cargo.toml", "[package]\nname = \"game\"\n\n[dependencies]\nabyss-ffi = { workspace = true }\nacme-demo = { workspace = true }\n");
        Write("game/packages/acme.trees/package.json", """{ "abyssPackage": 1, "id": "acme.trees", "version": "1.0.0" }""");
        Write("game/packages/acme.trees/rust/Cargo.toml", "[package]\nname = \"acme-trees\"\n\n[target.'cfg(windows)'.dependencies]\ndemo = { path = \"../../acme.demo/rust\", package = \"acme-demo\" }\n");
        Write("game/packages/acme.rocks/package.json", """{ "abyssPackage": 1, "id": "acme.rocks", "version": "1.0.0" }""");
        Write("game/packages/acme.rocks/rust/Cargo.toml", "[package]\nname = \"acme-rocks\"\n\n[dev-dependencies.acme-demo]\nworkspace = true\n");
        Write("game/packages/acme.near/package.json", """{ "abyssPackage": 1, "id": "acme.near", "version": "1.0.0" }""");
        Write("game/packages/acme.near/rust/Cargo.toml", "[package]\nname = \"acme-near\"\n\n[dependencies]\nacme-demo-core = { workspace = true }\n\n[features]\nacme-demo = []\n");

        PackageUsers users = PackageRemoval.UsersOf(Home, "acme.demo");

        Assert.Equal(["packages/acme.rocks/rust/Cargo.toml", "packages/acme.trees/rust/Cargo.toml", "rust/Cargo.toml"], users.Crates);
        Assert.True(users.Any);
        Assert.Empty(PackageRemoval.UsersOf(Home, "acme.trees").Crates);
        Assert.Equal("acme-demo", RustCrates.NameOf(Path.Combine(Package, "rust", "Cargo.toml")));
        Assert.Null(RustCrates.NameOf(Path.Combine(Home, "rust", "nowhere.toml")));
    }

    /// <summary>
    /// A package removed goes into the trash whole, and its project's build files with it; one the
    /// game has not is refused, and one the trash will not take for a reason of its own is as it was,
    /// the trash asked once.
    /// </summary>
    [Fact]
    public void APackageIsRemovedIntoTheTrash()
    {
        Dictionary<string, string> before = Contents(Package);
        List<string> trashed = [];

        PackageRemoval.Remove(Home, "acme.demo", Trash(trashed));

        Assert.False(Directory.Exists(Package));
        Assert.False(Directory.Exists(Path.Combine(Home, "obj", "packages", "acme.demo")));
        Assert.Equal(before, Contents(Assert.Single(trashed)));
        Assert.Throws<InvalidOperationException>(() => PackageRemoval.Remove(Home, "acme.demo", Trash(trashed)));
        Assert.Throws<InvalidOperationException>(() => PackageRemoval.Remove(Home, "..", Trash(trashed)));

        Write("game/packages/acme.trees/package.json", """{ "abyssPackage": 1, "id": "acme.trees", "version": "1.0.0" }""");
        int asked = 0;
        IOException refused = Assert.Throws<IOException>(() => PackageRemoval.Remove(Home, "acme.trees", _ =>
        {
            asked++;
            throw new IOException("no trash on this drive");
        }));
        Assert.Equal(("no trash on this drive", 1), (refused.Message, asked));
        Assert.True(File.Exists(Path.Combine(Home, "packages", "acme.trees", "package.json")));
    }

    /// <summary>
    /// A package a program watches - as a code editor with the game's solution open watches each
    /// package's scripts - cannot be moved into the trash whole; it is removed all the same, a copy
    /// of it in the trash and nothing of it left aside. Windows, where a folder watched cannot be moved.
    /// </summary>
    [Fact]
    public void APackageAProgramWatchesIsRemovedAllTheSame()
    {
        Dictionary<string, string> before = Contents(Package);
        List<string> trashed = [];
        using (var watcher = new FileSystemWatcher(Path.Combine(Package, "scripts")) { IncludeSubdirectories = true, EnableRaisingEvents = true })
        {
            PackageRemoval.Remove(Home, "acme.demo", Trash(trashed));
        }

        Assert.False(Directory.Exists(Package));
        Assert.Equal(before, Contents(Assert.Single(trashed)));
        string removing = Path.Combine(Home, "obj", "removing");
        Assert.True(!Directory.Exists(removing) || !Directory.EnumerateFileSystemEntries(removing).Any(), "nothing is left aside");
    }

    /// <summary>
    /// A package a file of which is open in a program that shares it with nobody is not removed, and
    /// is as it was - what had been deleted put back, the trash given nothing - the file it was said.
    /// Windows, where a file held that way cannot be deleted.
    /// </summary>
    [Fact]
    public void APackageWithAFileHeldOpenIsAsItWas()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Dictionary<string, string> before = Contents(Package);
        List<string> trashed = [];
        string spin = Path.Combine(Package, "scripts", "Spin.cs");
        PackageHeldException held;
        using (File.Open(spin, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            held = Assert.Throws<PackageHeldException>(() => PackageRemoval.Remove(Home, "acme.demo", Trash(trashed)));
        }

        Assert.Equal(spin, held.Path);
        Assert.Equal(before, Contents(Package));
        Assert.Empty(trashed);
        Assert.False(Directory.EnumerateFileSystemEntries(Path.Combine(Home, "obj", "removing")).Any(), "nothing is left aside");
        Assert.True(File.Exists(Path.Combine(Home, "obj", "packages", "acme.demo", "Acme.Demo.csproj")), "its build files stay with it");
    }
}
