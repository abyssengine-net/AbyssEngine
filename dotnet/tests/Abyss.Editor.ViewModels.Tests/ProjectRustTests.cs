using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game's Rust in the project browser, and its packages': each a crate in a <c>rust</c> folder,
/// shown only with a file in it, as most games have no Rust; a crate made from the Create menu; its
/// files drawn as Rust and opened in the code editor; and its folder watched for whether it is
/// shown or not.
/// </summary>
public sealed class ProjectRustTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-rust-{Guid.NewGuid():N}");

    public ProjectRustTests()
    {
        Make("Game.csproj", "<Project />");
        Make("assets/textures/wall.png", "wall");
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Make("packages/acme.demo/package.json", """{ "abyssPackage": 1, "id": "acme.demo", "displayName": "Acme Demo", "version": "1.2.0" }""");
        Make("packages/acme.demo/scripts/Body.cs", "struct Body { }");
        Make("packages/acme.empty/package.json", """{ "abyssPackage": 1, "id": "acme.empty", "version": "1.0.0" }""");
        Directory.CreateDirectory(In("packages/acme.empty/rust"));
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private void Make(string path, string text)
    {
        string full = In(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string In(string path) => Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel();
        project.Scan(Assets, AssetDatabase.Open(Assets), ["shaders", "scripts", PackageFiles.Rust]);
        return project;
    }

    private static string[] Tops(ProjectViewModel project) => [.. project.Tops.Select(top => top.Path)];

    /// <summary>
    /// A rust folder is shown only with a file in it, the game's last after its scripts and a
    /// package's with the package's; one that is not there or has nothing in it is not, and is
    /// watched all the same, the game's, so a file put there shows it.
    /// </summary>
    [Fact]
    public void ARustFolderIsShownOnlyWithAFileInIt()
    {
        ProjectViewModel project = Scanned();
        Assert.Equal(["assets", "scripts"], Tops(project));
        Assert.False(Directory.Exists(In("rust")), "shown only with a file in it, none is made");
        Assert.Contains(In("rust"), project.TopPaths);

        Directory.CreateDirectory(In("rust/src"));
        project.Rescan();
        Assert.Equal(["assets", "scripts"], Tops(project));

        Make("rust/src/lib.rs", "//! the game's");
        Assert.True(project.Rescan());
        Assert.Equal(["assets", "scripts", "rust"], Tops(project));
        Assert.Equal(1, project.TopPaths.Count(path => path == In("rust")));

        project.Show("acme.empty");
        Assert.DoesNotContain("packages/acme.empty/rust", Tops(project));

        Make("packages/acme.demo/rust/Cargo.toml", "[package]\nname = \"acme-demo\"\n");
        project.Rescan();
        project.Show("acme.demo");
        Assert.Equal(["packages/acme.demo/scripts", "packages/acme.demo/rust"], Tops(project));
    }

    /// <summary>
    /// A package's native folder is shown with the package once it has a file, last; one empty, or
    /// none, is not, and a game has none. Its libraries are native libraries, each by its
    /// platform's name for one, drawn full as the game uses them though nothing opens them, saying
    /// which platform; a license beside them, or a library outside a native folder, is not one.
    /// </summary>
    [Fact]
    public void APackagesNativeFolderIsShownWithItsLibrariesByPlatform()
    {
        Directory.CreateDirectory(In("packages/acme.demo/native/win-x64"));
        Make("native/win-x64/game.dll", "the game's, which nothing reads");
        ProjectViewModel project = Scanned();
        project.Show("acme.demo");
        Assert.Equal(["packages/acme.demo/scripts"], Tops(project));

        Make("packages/acme.demo/native/win-x64/box2d.dll", "MZ");
        Make("packages/acme.demo/native/linux-x64/libbox2d.so", "ELF");
        Make("packages/acme.demo/native/osx-arm64/libbox2d.dylib", "Mach-O");
        Make("packages/acme.demo/native/LICENSE-Box2D.txt", "MIT");
        project.Rescan();
        project.Show("acme.demo");
        Assert.Equal(["packages/acme.demo/scripts", "packages/acme.demo/native"], Tops(project));
        project.Show(null);
        Assert.DoesNotContain("native", Tops(project));

        (string Path, string Platform)[] libraries = [
            ("packages/acme.demo/native/win-x64/box2d.dll", "Windows"),
            ("packages/acme.demo/native/linux-x64/libbox2d.so", "Linux"),
            ("packages/acme.demo/native/osx-arm64/libbox2d.dylib", "macOS")];
        foreach ((string path, string platform) in libraries)
        {
            AssetEntryViewModel library = project.Entries.Single(entry => entry.Path == path);
            Assert.Equal(AssetFlavor.NativeLibrary, library.Flavor);
            Assert.True(library.IsNativeLibrary);
            Assert.False(library.Usable);
            Assert.Equal(0.9, library.Emphasis);
            Assert.Equal(platform, AssetShelf.PlatformOfLibrary(path));
            Assert.StartsWith($"a native library for {platform}, ", library.Report, StringComparison.Ordinal);
            Assert.Contains("Plugin", library.Kinds);
        }

        AssetEntryViewModel license = project.Entries.Single(entry => entry.Path == "packages/acme.demo/native/LICENSE-Box2D.txt");
        Assert.Equal(AssetFlavor.Text, license.Flavor);
        Assert.Equal(0.45, license.Emphasis);
        Assert.Null(AssetShelf.PlatformOfLibrary("assets/plugins/box2d.dll"));
        Assert.Null(AssetShelf.PlatformOfLibrary("packages/acme.demo/native/libbox2d.so.txt"));
        Assert.Equal("Linux", AssetShelf.PlatformOfLibrary("packages/acme.demo/native/linux-x64/libbox2d.so.3"));
        Assert.Equal("Windows", AssetShelf.PlatformOfLibrary(@"packages\acme.demo\native\win-x64\BOX2D.DLL"));
    }

    /// <summary>
    /// A crate's files are Rust - its code and its manifest - found by <c>t:rust</c>, opened in the
    /// code editor rather than loaded, and shown in the inspector as their text with Open.
    /// </summary>
    [Fact]
    public void ARustFileIsOpenedInTheCodeEditor()
    {
        Make("rust/Cargo.toml", "[package]\nname = \"game\"\n");
        Make("rust/src/lib.rs", "//! the game's");
        ProjectViewModel project = Scanned();
        List<string> opened = [];
        project.OpenRequested += opened.Add;

        AssetEntryViewModel library = project.Entries.Single(entry => entry.Path == "rust/src/lib.rs");
        AssetEntryViewModel manifest = project.Entries.Single(entry => entry.Path == "rust/Cargo.toml");
        Assert.All((AssetEntryViewModel[])[library, manifest], entry =>
        {
            Assert.Equal(AssetFlavor.Rust, entry.Flavor);
            Assert.True(entry.IsRust && entry.Usable);
            Assert.Contains("Rust", entry.Kinds);
        });
        Assert.Equal(AssetFlavor.Unknown, AssetShelf.FlavorOf("rustfmt.toml"));

        project.Activate(library);

        Assert.Equal([In("rust/src/lib.rs")], opened);
        ScriptViewModel shown = project.Script!;
        Assert.Equal(("Rust", "rust/src/lib.rs"), (shown.Kind, shown.Path));
    }

    /// <summary>
    /// The Create menu's Rust Crate makes the crate of what is shown - the game's, named after its
    /// folder, or the package's, after its id - its manifest and a library with one plugin, picks its
    /// library and shows its folder; and then no second, nor one where a library is in the way.
    /// </summary>
    [Fact]
    public void ARustCrateIsMadeForTheGameOrThePackageShown()
    {
        ProjectViewModel project = Scanned();
        Assert.Null(project.Making.WhyNoCrate);

        FileChange made = project.Making.NewCrate()!;

        string crate = RustCrateTemplate.NameFor(Path.GetFileName(_game));
        Assert.True(made.Done, made.Said);
        Assert.Equal(RustCrateTemplate.Manifest(crate), File.ReadAllText(In("rust/Cargo.toml")));
        Assert.Equal(RustCrateTemplate.Library(crate), File.ReadAllText(In("rust/src/lib.rs")));
        Assert.Equal("rust/src/lib.rs", project.Picked?.Path);
        Assert.Contains("rust", Tops(project));
        Assert.Contains("has a crate already", project.Making.WhyNoCrate, StringComparison.Ordinal);
        Assert.Null(project.Making.NewCrate());

        project.Show("acme.demo");
        Assert.Null(project.Making.WhyNoCrate);
        Assert.True(project.Making.NewCrate()!.Done);
        Assert.Contains("name = \"acme-demo\"", File.ReadAllText(In("packages/acme.demo/rust/Cargo.toml")), StringComparison.Ordinal);
        Assert.Contains("pub struct AcmeDemoPlugin;", File.ReadAllText(In("packages/acme.demo/rust/src/lib.rs")), StringComparison.Ordinal);

        Make("packages/acme.empty/rust/src/lib.rs", "// someone's own");
        project.Show("acme.empty");
        FileChange refused = project.Making.NewCrate()!;
        Assert.False(refused.Done);
        Assert.Contains("packages/acme.empty/rust/src/lib.rs is there already", refused.Said, StringComparison.Ordinal);
        Assert.False(File.Exists(In("packages/acme.empty/rust/Cargo.toml")));
        Assert.Equal("// someone's own", File.ReadAllText(In("packages/acme.empty/rust/src/lib.rs")));

        // No rust folder beside the assets, as in the editor's own demo: no crate is made, whatever is there.
        var none = new ProjectViewModel();
        none.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        Assert.StartsWith("No game is open", none.Making.WhyNoCrate, StringComparison.Ordinal);
        Assert.Null(none.Making.NewCrate());
    }

    /// <summary>A crate's name and its plugin's from a game's folder or a package's id: lowercase words joined by hyphens, a letter first.</summary>
    [Theory]
    [InlineData("Abyss.Orbit", "abyss-orbit", "AbyssOrbitPlugin")]
    [InlineData("acme.fx-pack", "acme-fx-pack", "AcmeFxPackPlugin")]
    [InlineData("3D Game", "game-3d-game", "Game3dGamePlugin")]
    [InlineData("!!!", "game", "GamePlugin")]
    public void ACratesNameIsSpelledFromItsGameOrPackage(string spelled, string crate, string plugin)
    {
        Assert.Equal(crate, RustCrateTemplate.NameFor(spelled));
        Assert.Equal(plugin, RustCrateTemplate.PluginFor(crate));
        Assert.Contains($"abyss_ffi::plugin!({plugin});", RustCrateTemplate.Library(crate), StringComparison.Ordinal);
        Assert.StartsWith($"[package]\nname = \"{crate}\"\n", RustCrateTemplate.Manifest(crate).Replace("\r\n", "\n"), StringComparison.Ordinal);
    }

    /// <summary>
    /// A folder not there yet is waited for, not watched, and heard as it comes; followed again it is
    /// watched itself, and a file put in it heard; gone, it is waited for again.
    /// </summary>
    [Fact]
    public void AFolderWaitedForIsWatchedOnceItComes()
    {
        string rust = In("rust");
        using var watcher = new ProjectWatcher([Assets, rust]);
        Assert.Equal(1, watcher.Watched);

        Directory.CreateDirectory(rust);
        Assert.True(Heard(watcher), "the folder coming");

        watcher.Follow([Assets, rust]);
        Assert.Equal(2, watcher.Watched);

        Make("rust/Cargo.toml", "[package]");
        Assert.True(Heard(watcher), "a file in it");

        // Gone, it is waited for again, and heard as it comes back.
        Directory.Delete(rust, recursive: true);
        Assert.True(Heard(watcher), "the folder going");
        watcher.Follow([Assets, rust]);
        Assert.Equal(1, watcher.Watched);
        Directory.CreateDirectory(rust);
        Assert.True(Heard(watcher), "the folder coming back");
    }

    private static bool Heard(ProjectWatcher watcher)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (watcher.Due())
            {
                return true;
            }

            Thread.Sleep(20);
        }

        return false;
    }
}
