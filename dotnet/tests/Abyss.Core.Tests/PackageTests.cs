using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Packages: what a package's <c>package.json</c> says, which folders of a game's are packages, and
/// a world reading a package's files by their path in it.
/// </summary>
public sealed class PackageTests : IDisposable
{
    private const string Flat =
        """
        struct P {
            @color color: vec4<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> p: P;
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-packages-" + Guid.NewGuid().ToString("N"));

    public PackageTests() => Directory.CreateDirectory(Path.Combine(_root, "assets"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>A package of the game's, its folder named <paramref name="folder"/>, with <paramref name="manifest"/> for its <c>package.json</c>.</summary>
    private string Package(string folder, string? manifest)
    {
        string at = Path.Combine(_root, GamePackages.FolderName, folder);
        Directory.CreateDirectory(Path.Combine(at, "assets", "materials"));
        Directory.CreateDirectory(Path.Combine(at, "shaders"));
        if (manifest is not null)
        {
            File.WriteAllText(Path.Combine(at, PackageManifest.FileName), manifest);
        }

        return at;
    }

    private static string Manifest(string id, string version = "1.0.0") =>
        $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "{{version}}" }""";

    /// <summary>Every field a manifest has is read; one it does not give is none, and its name is its id.</summary>
    [Fact]
    public void AManifestIsReadWithEveryField()
    {
        PackageManifest manifest = PackageManifest.Parse(
            """
            {
              "abyssPackage": 1,
              "id": "acme.physics",
              "displayName": "Acme Physics",
              "namespace": "Acme.Physics3D",
              "version": "1.2.0-beta.1",
              "description": "Rigid bodies, colliders and joints.",
              "author": { "name": "Acme Games", "url": "https://acme.example", "email": "hi@acme.example" },
              "copyright": "© 2026 Acme Games",
              "license": "MIT",
              "engine": "^0.1",
              "dependencies": { "acme.math": "^2.0" },
              "nuget": { "CommunityToolkit.HighPerformance": "8.4.0", "Acme.Native": "2.0.0-beta.1+build.7" },
              "native": [
                { "name": "Box2D", "version": "3.1.1", "license": "MIT", "url": "https://box2d.org", "licenseFile": "native/LICENSE-Box2D.txt" },
                { "name": "zlib", "version": "1.3.1", "license": "Zlib" }
              ],
              "category": "tools/physics",
              "keywords": ["physics", "3d", 7],
              "platforms": ["android", "ios", "android"],
              "exclusive": "physics-engine",
              "icon": "icon.png",
              "documentation": "https://acme.example/physics",
            }
            """);

        Assert.Equal(("acme.physics", "Acme Physics", "1.2.0-beta.1"), (manifest.Id, manifest.DisplayName, manifest.Version));
        Assert.Equal("Rigid bodies, colliders and joints.", manifest.Description);
        Assert.Equal(new PackageAuthor("Acme Games", "https://acme.example", "hi@acme.example"), manifest.Author);
        Assert.Equal(("© 2026 Acme Games", "MIT", "^0.1"), (manifest.Copyright, manifest.License, manifest.Engine));
        Assert.Equal("^2.0", Assert.Single(manifest.Dependencies, need => need.Key == "acme.math").Value);
        Assert.Equal("8.4.0", manifest.NuGet["communitytoolkit.highperformance"]);
        Assert.Equal("2.0.0-beta.1+build.7", manifest.NuGet["Acme.Native"]);
        Assert.Equal([new PackageNativeSource("Box2D", "3.1.1", "MIT", "https://box2d.org", "native/LICENSE-Box2D.txt"), new PackageNativeSource("zlib", "1.3.1", "Zlib", null, null)], manifest.Native);
        // An icon it names is left unread: a package's icon is the store's, uploaded apart from any version.
        Assert.Equal(("tools/physics", "https://acme.example/physics"), (manifest.Category, manifest.Documentation));
        Assert.Equal(["physics", "3d"], manifest.Keywords);
        Assert.Equal("Acme.Physics3D", manifest.Namespace);
        Assert.Equal(["android", "ios"], manifest.Platforms);
        Assert.Equal("physics-engine", manifest.Exclusive);
        Assert.True(manifest.IsFor("ios"));
        Assert.False(manifest.IsFor("windows"));

        PackageManifest bare = PackageManifest.Parse("""{ "abyssPackage": 1, "id": "acme.math", "version": "2.0.1", "author": "Acme" }""");
        Assert.Equal("acme.math", bare.DisplayName);
        Assert.Equal(new PackageAuthor("Acme"), bare.Author);
        Assert.Null(bare.Description);
        Assert.Empty(bare.Dependencies);
        Assert.Empty(bare.NuGet);
        Assert.Empty(bare.Native);
        Assert.Empty(bare.Keywords);
        Assert.Empty(bare.Platforms);
        Assert.Null(bare.Exclusive);
        Assert.All(PackageManifest.PlatformNames, platform => Assert.True(bare.IsFor(platform)));
        Assert.Equal("Acme.Math", bare.Namespace);
        Assert.Equal("Acme.Math", PackageManifest.Parse("""{ "abyssPackage": 1, "id": "acme.math", "version": "2.0.1", "namespace": null }""").Namespace);
        Assert.Equal("Acme.FxPack.Two", PackageManifest.NamespaceOf("acme.fx-pack.two"));
        Assert.Equal("Acme.Math", new PackageManifest { Id = "acme.math", DisplayName = "Math", Version = "1.0.0" }.Namespace);
    }

    /// <summary>A manifest says it is a package's, of a version this build reads, with an id and a version that are ones, and needs each by an id.</summary>
    [Theory]
    [InlineData("""{ "id": "acme.physics", "version": "1.0.0" }""", "abyssPackage")]
    [InlineData("""{ "abyssPackage": 2, "id": "acme.physics", "version": "1.0.0" }""", "version 2")]
    [InlineData("""{ "abyssPackage": 1, "version": "1.0.0" }""", "\"id\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "Acme", "version": "1.0.0" }""", "no package's id")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics" }""", "\"version\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0" }""", "no version")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "dependencies": ["acme.math"] }""", "\"dependencies\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "dependencies": { "math": "^1.0" } }""", "\"math\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "dependencies": { "acme.math": 1 } }""", "\"acme.math\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "dependencies": { "acme.math": ">=1.0" } }""", "asks for \">=1.0\", which is no range of versions")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "namespace": "Acme.3D" }""", "\"namespace\" is no C# namespace: \"Acme.3D\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "namespace": 7 }""", "\"namespace\" is no C# namespace: 7")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "namespace": "Acme..Physics" }""", "no C# namespace")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "nuget": ["Newtonsoft.Json"] }""", "\"nuget\" is not each")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "nuget": { "Bad Id!": "1.0.0" } }""", "'Bad Id!' is no NuGet package's id")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "nuget": { "Newtonsoft.Json": "[13.0,14.0)" } }""", "asks for \"[13.0,14.0)\", which is no exact version")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "nuget": { "Newtonsoft.Json": "13.*" } }""", "which is no exact version")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "nuget": { "Newtonsoft.Json": 13 } }""", "asks for 13,")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "native": { "name": "Box2D" } }""", "\"native\" is not a list")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "native": ["Box2D"] }""", "lists \"Box2D\", which is not what a native library is built from")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "native": [{ "version": "3.1.1", "license": "MIT" }] }""", "gives no \"name\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "native": [{ "name": "Box2D", "license": "MIT" }] }""", "native Box2D gives no \"version\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "native": [{ "name": "Box2D", "version": "3.1.1" }] }""", "native Box2D gives no \"license\"")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "native": [{ "name": "Box2D", "version": "3.1.1", "license": "MIT", "licenseFile": "LICENSE" }] }""", "\"LICENSE\", is not a file in its native folder")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "native": [{ "name": "Box2D", "version": "3.1.1", "license": "MIT", "licenseFile": "native/../../secret" }] }""", "is not a file in its native folder")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "platforms": "android" }""", "\"platforms\" is not a list")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "platforms": ["Android"] }""", "platform \"Android\" is none a game is built for: windows, linux, macos, web, android, ios")]
    [InlineData("""{ "abyssPackage": 1, "id": "acme.physics", "version": "1.0.0", "exclusive": "Purchases Store" }""", "\"exclusive\" \"Purchases Store\" is not lowercase letters")]
    [InlineData("""{ nope""", "cannot be read")]
    [InlineData("""[1]""", "abyssPackage")]
    public void AManifestThatIsNotOneIsRefusedSayingWhy(string json, string why)
    {
        var error = Assert.Throws<FormatException>(() => PackageManifest.Parse(json));
        Assert.Contains(why, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A version is what the registry takes: three numbers, and a pre-release after them if it has
    /// one; no number with a leading zero or past an int, no build after +, 64 characters at most.
    /// </summary>
    [Theory]
    [InlineData("1.2.0", true)]
    [InlineData("0.0.0", true)]
    [InlineData("10.20.30", true)]
    [InlineData("2147483647.0.0", true)]
    [InlineData("1.2.0-beta.1", true)]
    [InlineData("1.2.0-rc-2", true)]
    [InlineData("1.0.0-beta.0", true)]
    [InlineData("1.0.0-01a", true)]
    [InlineData("1.0.0--1", true)]
    [InlineData("1.2.0-rc-2+build.7", false)]
    [InlineData("1.2.0+20261015", false)]
    [InlineData("1.0.0-beta.01", false)]
    [InlineData("2147483648.0.0", false)]
    [InlineData("1.2", false)]
    [InlineData("1.2.0.4", false)]
    [InlineData("01.2.0", false)]
    [InlineData("1.x.0", false)]
    [InlineData("1.2.0-", false)]
    [InlineData("1.2.0-beta..1", false)]
    [InlineData("1.2.0-beta_1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AVersionIsThreeNumbersAndMaybeAPreRelease(string? version, bool one) =>
        Assert.Equal(one, PackageManifest.IsVersion(version));

    /// <summary>A version is 64 characters at most, the registry's longest.</summary>
    [Fact]
    public void AVersionIsSixtyFourCharactersAtMost() =>
        Assert.Equal((true, false), (PackageManifest.IsVersion("1.0.0-" + new string('a', 58)), PackageManifest.IsVersion("1.0.0-" + new string('a', 59))));

    /// <summary>
    /// A NuGet package's version is one exact version as NuGet writes it - two to four numbers, a
    /// pre-release and build metadata if any - never a range or a floating one; its id is letters,
    /// digits, dots, hyphens and underscores.
    /// </summary>
    [Theory]
    [InlineData("13.0.3", true)]
    [InlineData("1.0", true)]
    [InlineData("1.2.3.4", true)]
    [InlineData("2.0.0-beta.1", true)]
    [InlineData("2.0.0-rc-2+sha.7", true)]
    [InlineData("1", false)]
    [InlineData("1.2.3.4.5", false)]
    [InlineData("[1.0,2.0)", false)]
    [InlineData("1.0.*", false)]
    [InlineData("13.*", false)]
    [InlineData("1.0-", false)]
    [InlineData("1.0+", false)]
    [InlineData("1.0.0-be ta", false)]
    [InlineData("v1.0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ANuGetVersionIsOneExactVersion(string? version, bool one) =>
        Assert.Equal(one, PackageManifest.IsNuGetVersion(version));

    /// <summary>A NuGet package's id, as NuGet takes one.</summary>
    [Theory]
    [InlineData("Newtonsoft.Json", true)]
    [InlineData("_Private-Pack.2", true)]
    [InlineData("7Zip", true)]
    [InlineData(".Leading", false)]
    [InlineData("-Leading", false)]
    [InlineData("Has Space", false)]
    [InlineData("Slash/Id", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ANuGetIdIsAsNuGetTakesOne(string? id, bool one) =>
        Assert.Equal(one, PackageManifest.IsNuGetId(id));

    /// <summary>A NuGet package's id is a hundred letters long at most.</summary>
    [Fact]
    public void ANuGetIdIsAHundredLongAtMost()
    {
        Assert.True(PackageManifest.IsNuGetId(new string('a', 100)));
        Assert.False(PackageManifest.IsNuGetId(new string('a', 101)));
    }

    /// <summary>An id is dotted lowercase words; a path in a package is split at its first <c>://</c> and joined the same way.</summary>
    [Fact]
    public void APathInAPackageIsSplitAndJoined()
    {
        Assert.All(["acme.physics", "acme.physics-extras", "a1.b2.c3"], id => Assert.True(PackagePath.IsId(id), id));
        Assert.All(["", null, "acme", "Acme.physics", "acme..physics", "acme.1physics", "acme.phys_ics", "acme."], id => Assert.False(PackagePath.IsId(id), id));

        Assert.Equal(("acme.physics", "models/rock.glb"), PackagePath.Split("acme.physics://models/rock.glb"));
        Assert.Equal((null, "models/rock.glb"), PackagePath.Split("models/rock.glb"));
        Assert.Equal("acme.physics://models/rock.glb", PackagePath.Join("acme.physics", "models/rock.glb"));
        Assert.Equal("models/rock.glb", PackagePath.Join(null, "models/rock.glb"));

        Assert.Equal("shaders/glow.wgsl", PackagePath.ShaderNamed("glow.wgsl"));
        Assert.Equal("acme.physics://shaders/fx/noise.wgsl", PackagePath.ShaderNamed("acme.physics://fx/noise.wgsl"));
        Assert.Equal("glow.wgsl", PackagePath.ShaderIn("shaders/glow.wgsl"));
        Assert.Equal("acme.physics://fx/noise.wgsl", PackagePath.ShaderIn("acme.physics://shaders/fx/noise.wgsl"));
        Assert.Null(PackagePath.ShaderIn("textures/glow.png"));
        Assert.Null(PackagePath.ShaderIn("acme.physics://textures/glow.png"));
    }

    /// <summary>A game's packages are the folders of its packages folder each holding a manifest of the id it is named by; any other is left out, saying why.</summary>
    [Fact]
    public void AGamesPackagesAreItsFoldersNamedByTheirIds()
    {
        Assert.Empty(GamePackages.In(_root));

        Package("acme.physics", Manifest("acme.physics", "1.2.0"));
        Package("acme.math", Manifest("acme.math", "2.0.1"));
        Package("acme.wrong", Manifest("acme.other"));
        Package("acme.broken", "{ nope");
        Package("acme.bare", manifest: null);

        List<string> refused = [];
        IReadOnlyList<InstalledPackage> found = GamePackages.In(_root, refused.Add);

        Assert.Equal(["acme.math", "acme.physics"], found.Select(package => package.Manifest.Id));
        Assert.Equal(Path.Combine(_root, GamePackages.FolderName, "acme.physics"), found[1].Folder);
        Assert.Equal("1.2.0", found[1].Manifest.Version);
        Assert.Equal(3, refused.Count);
        Assert.Contains(refused, why => why.Contains("acme.wrong", StringComparison.Ordinal) && why.Contains("acme.other", StringComparison.Ordinal));
        Assert.Contains(refused, why => why.Contains("acme.broken", StringComparison.Ordinal) && why.Contains("cannot be read", StringComparison.Ordinal));
        Assert.Contains(refused, why => why.Contains("acme.bare", StringComparison.Ordinal) && why.Contains(PackageManifest.FileName, StringComparison.Ordinal));
    }

    /// <summary>
    /// A world puts a game's packages in and reads a package's material file by its path in it, the
    /// shader the file names the package's own; its files are found on disk by the same paths. An id
    /// that is not one is refused, and a package taken out is read from no more.
    /// </summary>
    [Fact]
    public void AWorldReadsAPackagesFilesByTheirPathInIt()
    {
        string package = Package("acme.demo", Manifest("acme.demo"));
        File.WriteAllText(Path.Combine(package, "shaders", "flat.wgsl"), Flat);
        File.WriteAllText(Path.Combine(package, "assets", "materials", "red.mat"), """{ "abyssMaterial": 1, "shader": "acme.demo://shaders/flat.wgsl" }""");
        File.WriteAllText(Path.Combine(package, "assets", "materials", "blue.mat"), """{ "abyssMaterial": 1 }""");

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        Assert.Equal("acme.demo", Assert.Single(GamePackages.PutInto(world, _root)).Manifest.Id);
        Assert.Equal(package, world.PackageFolders["acme.demo"]);

        MaterialId red = world.LoadMaterial("acme.demo://materials/red.mat");
        Assert.Equal(world.LoadShader("acme.demo://flat.wgsl"), world.ShaderOf(red));

        Assert.Equal(Path.Combine(package, "assets", "materials/red.mat"), world.AssetFileOf("acme.demo://materials/red.mat"));
        Assert.Equal(Path.Combine(package, "shaders", "flat.wgsl"), world.ShaderFileOf("acme.demo://flat.wgsl"));
        Assert.Equal(Path.Combine(_root, "assets", "materials/red.mat"), world.AssetFileOf("materials/red.mat"));
        Assert.Equal(Path.Combine(_root, "shaders", "flat.wgsl"), world.ShaderFileOf("flat.wgsl"));
        Assert.Null(world.AssetFileOf("acme.other://materials/red.mat"));

        // A material naming its shader by identity finds it where the index says it is now, a
        // package's named as the engine names it.
        AssetGuid flat = AssetGuid.Parse("0f1e2d3c4b5a69788796a5b4c3d2e1f0");
        Directory.CreateDirectory(Path.Combine(package, "shaders", "moved"));
        File.WriteAllText(Path.Combine(package, "shaders", "moved", "flat.wgsl"), Flat);
        File.WriteAllText(Path.Combine(package, "assets", "materials", "moved.mat"), $$"""{ "abyssMaterial": 1, "shader": "acme.demo://shaders/gone.wgsl", "ids": { "shader": "{{flat}}" } }""");
        world.UseAssetIndex([], [("acme.demo://moved/flat.wgsl", flat)]);
        MaterialId moved = world.LoadMaterial("acme.demo://materials/moved.mat");
        Assert.Equal(world.LoadShader("acme.demo://moved/flat.wgsl"), world.ShaderOf(moved));

        var refused = Assert.Throws<AbyssException>(() => world.PutPackage("Acme", package));
        Assert.Equal(AbyssStatus.InvalidPackage, refused.Status);

        Assert.True(world.TakeOutPackage("acme.demo"));
        Assert.False(world.TakeOutPackage("acme.demo"));
        Assert.Empty(world.PackageFolders);
        var gone = Assert.Throws<AbyssException>(() => world.LoadMaterial("acme.demo://materials/blue.mat"));
        Assert.Equal(AbyssStatus.InvalidPackage, gone.Status);
    }
}
