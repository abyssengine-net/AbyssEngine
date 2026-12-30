using System.IO.Compression;
using Abyss.Core;

namespace Abyss.Tooling.Tests;

/// <summary>
/// The package registry: versions compared and the ranges dependencies take; a package's files, hashed;
/// its archive, every file checked against its hash; and the registry, which Export writes into, a file
/// is added to, and a game installs from, with what each package needs.
/// </summary>
public sealed class PackageRegistryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-registry-" + Guid.NewGuid().ToString("N"));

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

    /// <summary>A package made in a folder of the test's own: its manifest, a note, and a file in each of its folders.</summary>
    private string Package(string at, string id, string version = "1.0.0", string fields = "")
    {
        Write($"{at}/package.json", $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "{{version}}"{{(fields.Length > 0 ? ", " + fields : "")}} }""");
        Write($"{at}/README.md", $"# {id}");
        Write($"{at}/assets/models/rock.glb", $"rock of {id}");
        Write($"{at}/assets/models/rock.glb.abyss", "{ \"version\": 1 }");
        Write($"{at}/shaders/noise.wgsl", "fn noise() {}");
        Write($"{at}/scripts/Rock.cs", $"namespace {PackageManifest.NamespaceOf(id)};");
        return Path.Combine(_root, at);
    }

    /// <summary>
    /// Versions are compared as semantic versions are: by their numbers, a pre-release before its
    /// release, its words numbers first, a number digits alone.
    /// </summary>
    [Fact]
    public void VersionsAreComparedAsSemanticVersionsAre()
    {
        string[] ordered = ["0.9.0", "1.0.0-2", "1.0.0--1", "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0", "1.0.1", "1.10.0", "2.0.0"];
        PackageVersion[] parsed = [.. ordered.Select(text => PackageVersion.Parse(text)!.Value)];
        Assert.Equal(ordered, parsed.Reverse().OrderBy(version => version).Select(version => version.ToString()));
        Assert.Null(PackageVersion.Parse("1.2.0+build.7"));
        Assert.Null(PackageVersion.Parse("1.2"));

        var version = new PackageVersion(1, 2, 3);
        Assert.Equal(("1.2.4", "1.3.0", "2.0.0"), (version.Next(PackageBump.Patch).ToString(), version.Next(PackageBump.Minor).ToString(), version.Next(PackageBump.Major).ToString()));
        Assert.Equal("1.2.0", new PackageVersion(1, 2, 0, "rc.1").Next(PackageBump.Patch).ToString());
    }

    /// <summary>
    /// <c>^</c> takes up to the next major, or below 1 the next minor, or below 0.1 the next patch;
    /// <c>~</c> up to the next minor; a version alone itself; a part left out of <c>^</c> or <c>~</c>
    /// zero; a pre-release only where the range names one of its numbers.
    /// </summary>
    [Theory]
    [InlineData("^1.2.0", "1.2.0", true)]
    [InlineData("^1.2.0", "1.9.9", true)]
    [InlineData("^1.2.0", "2.0.0", false)]
    [InlineData("^1.2.0", "1.1.9", false)]
    [InlineData("^0.2.3", "0.2.9", true)]
    [InlineData("^0.2.3", "0.3.0", false)]
    [InlineData("^0.0.3", "0.0.3", true)]
    [InlineData("^0.0.3", "0.0.4", false)]
    [InlineData("^1.0", "1.5.0", true)]
    [InlineData("^1", "1.9.0", true)]
    [InlineData("^0.0", "0.0.9", true)]
    [InlineData("^0.0", "0.1.0", false)]
    [InlineData("~1.2.0", "1.2.9", true)]
    [InlineData("~1.2.0", "1.3.0", false)]
    [InlineData("~1", "1.9.0", true)]
    [InlineData("~1", "2.0.0", false)]
    [InlineData("1.2.0", "1.2.0", true)]
    [InlineData("1.2.0", "1.2.1", false)]
    [InlineData(" ^1.2.0 ", "1.3.0", true)]
    [InlineData("^1.2.0", "1.3.0-beta", false)]
    [InlineData("^1.2.0-beta", "1.2.0-rc", true)]
    [InlineData("^1.2.0-beta", "1.2.0", true)]
    [InlineData("1.2.0-beta", "1.2.0-beta", true)]
    public void ARangeTakesWhatItSays(string range, string version, bool takes) =>
        Assert.Equal(takes, PackageVersion.Parse(version)!.Value.Satisfies(range));

    /// <summary>What is no range takes nothing, and is said to be none.</summary>
    [Theory]
    [InlineData(">=1.0.0")]
    [InlineData("1.0")]
    [InlineData("^")]
    [InlineData("^1.x")]
    [InlineData("~1.2.3.4")]
    [InlineData("^1.2.0-")]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("^99999999999.0")]
    [InlineData("~1.2147483647")]
    [InlineData("^1.0.0-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void WhatIsNoRangeIsNone(string range)
    {
        Assert.False(PackageVersion.IsRange(range));
        Assert.False(new PackageVersion(1, 0, 0).Satisfies(range));
    }

    /// <summary>The newest version a range takes, of those there are.</summary>
    [Fact]
    public void TheNewestARangeTakesIsFound()
    {
        string[] versions = ["1.0.0", "1.4.2", "1.10.0", "2.0.0", "1.11.0-beta", "nonsense"];
        Assert.Equal("1.10.0", PackageVersion.Newest(versions, "^1.0.0"));
        Assert.Equal("1.4.2", PackageVersion.Newest(versions, "~1.4.0"));
        Assert.Null(PackageVersion.Newest(versions, "^3.0.0"));
    }

    /// <summary>
    /// A package carries its manifest, its notes and its folders, its Rust a crate as source, its
    /// Android code and its iOS code, each file with its sidecar, and its docs, hashed by its bytes;
    /// not a file or folder whose name starts with a dot, nor anything else beside them.
    /// </summary>
    [Fact]
    public void APackageCarriesItsManifestNotesAndFolders()
    {
        string folder = Package("acme.rock", "acme.rock");
        Write("acme.rock/LICENSE", "MIT");
        Write("acme.rock/notes.txt", "mine");
        Write("acme.rock/obj/built.dll", "built");
        Write("acme.rock/assets/.hidden/thing", "hidden");
        Write("acme.rock/assets/.DS_Store", "finder's");
        Write("acme.rock/package.files.json", "{}");
        Write("acme.rock/rust/Cargo.toml", "[package]");
        Write("acme.rock/rust/src/lib.rs", "//! rock");
        Write("acme.rock/android/java/acme/rock/Rock.java", "package acme.rock;");
        Write("acme.rock/android/libs/stone.aar", "aar");
        Write("acme.rock/ios/swift/Rock.swift", "enum Rock {}");
        Write("acme.rock/docs/overview.png", "a picture");

        Assert.Equal(
            ["LICENSE", "README.md", "android/java/acme/rock/Rock.java", "android/libs/stone.aar", "assets/models/rock.glb", "assets/models/rock.glb.abyss", "docs/overview.png", "ios/swift/Rock.swift", "package.json", "rust/Cargo.toml", "rust/src/lib.rs", "scripts/Rock.cs", "shaders/noise.wgsl"],
            PackageFiles.CarriedBy(folder));

        PackageFiles files = PackageFiles.Of(folder);
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", PackageFiles.HashOf(new MemoryStream()));
        Assert.Equal(files.Hashes, PackageFiles.Parse(files.ToJson()).Hashes);
        Assert.StartsWith("{\n  \"abyssPackageFiles\": 1,\n  \"files\": {\n    \"LICENSE\": \"", files.ToJson(), StringComparison.Ordinal);
        Assert.Throws<FormatException>(() => PackageFiles.Parse("""{ "files": { "a": "nothex" } }"""));
        Assert.Throws<FormatException>(() => PackageFiles.Parse("""{ "abyssPackageFiles": 1 }"""));
        Assert.Throws<FormatException>(() => PackageFiles.Parse("{"));
        Assert.Null(PackageFiles.Read(folder));
    }

    /// <summary>An archive holds what its package carries and their hashes, and is read back the same, checked; written out again, its hashes beside it.</summary>
    [Fact]
    public void AnArchiveIsReadBackAsItWasWritten()
    {
        string folder = Package("acme.rock", "acme.rock", "1.2.0");
        string archive = Path.Combine(_root, PackageArchive.NameOf("acme.rock", "1.2.0"));

        PackageFiles written = PackageArchive.Write(folder, archive);
        PackageInArchive read = PackageArchive.Read(archive);

        Assert.Equal("acme.rock-1.2.0.abypackage", Path.GetFileName(archive));
        Assert.Equal(("acme.rock", "1.2.0"), (read.Manifest.Id, read.Manifest.Version));
        Assert.Equal(written.Hashes, read.Files.Hashes);

        string copy = Path.Combine(_root, "copy");
        PackageArchive.Extract(archive, copy);
        Assert.Equal("rock of acme.rock", File.ReadAllText(Path.Combine(copy, "assets", "models", "rock.glb")));
        Assert.Equal(written.Hashes, PackageFiles.Read(copy)!.Hashes);
        Assert.Equal(written.Hashes, PackageFiles.Of(copy).Hashes);
    }

    /// <summary>
    /// A package's docs, the pictures its README shows, are carried by its archive and checked as the rest are, but a
    /// game's copy leaves them out: installed without them, its hashes those of what was installed, and an update
    /// takes none of a later version's.
    /// </summary>
    [Fact]
    public void APackagesDocsStayInItsArchive()
    {
        string folder = Package("acme.rock", "acme.rock");
        Write("acme.rock/docs/overview.png", "a picture");
        var registry = new PackageRegistry(Path.Combine(_root, "registry"));
        registry.Export(folder, "1.0.0");
        Assert.Contains("docs/overview.png", PackageArchive.Read(registry.ArchiveOf("acme.rock", "1.0.0")).Files.Hashes.Keys);

        string game = Path.Combine(_root, "game");
        registry.Install("acme.rock", "1.0.0", game);
        string copy = Path.Combine(game, "packages", "acme.rock");
        Assert.False(Directory.Exists(Path.Combine(copy, "docs")));
        Assert.DoesNotContain("docs/overview.png", PackageFiles.Read(copy)!.Hashes.Keys);
        Assert.False(PackageFiles.ChangesOf(copy)!.Any);

        Write("acme.rock/docs/detail.png", "another picture");
        registry.Export(folder, "1.1.0");
        PackageUpdate plan = registry.PlanUpdate("acme.rock", "1.1.0", game);
        Assert.NotEmpty(plan.Files);
        Assert.DoesNotContain(plan.Files, file => PackagePath.IsDocs(file.Path));
    }

    /// <summary>
    /// The same files make the same archive, byte for byte, however recently any of them was touched and
    /// whenever it is written: no entry says when.
    /// </summary>
    [Fact]
    public void TheSameFilesMakeTheSameArchive()
    {
        string folder = Package("acme.rock", "acme.rock", "1.2.0");
        string first = Path.Combine(_root, "first.abypackage");
        string second = Path.Combine(_root, "second.abypackage");

        PackageArchive.Write(folder, first);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(3));
        }

        PackageArchive.Write(folder, second);

        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));
        using ZipArchive zip = ZipFile.OpenRead(second);
        Assert.All(zip.Entries, entry => Assert.Equal(new DateTime(1980, 1, 1), entry.LastWriteTime.DateTime));
    }

    /// <summary>An archive that is not one is refused, saying why: a file changed, one its hashes do not list, Rust among them, one listed it lacks, a path out of the package, no hashes, no zip.</summary>
    [Fact]
    public void AnArchiveThatIsNotOneIsRefusedSayingWhy()
    {
        string folder = Package("acme.rock", "acme.rock");
        string archive = Path.Combine(_root, "rock.abypackage");
        PackageArchive.Write(folder, archive);

        string Changed(string name, Action<ZipArchive> change)
        {
            string copy = Path.Combine(_root, name);
            File.Copy(archive, copy, overwrite: true);
            using (ZipArchive zip = ZipFile.Open(copy, ZipArchiveMode.Update))
            {
                change(zip);
            }

            return copy;
        }

        void Add(ZipArchive zip, string path, string text)
        {
            using var write = new StreamWriter(zip.CreateEntry(path).Open());
            write.Write(text);
        }

        string Why(string file) => Assert.Throws<FormatException>(() => PackageArchive.Read(file)).Message;

        Assert.Equal("scripts/Rock.cs is not the file its hash says", Why(Changed("changed.abypackage", zip =>
        {
            zip.GetEntry("scripts/Rock.cs")!.Delete();
            Add(zip, "scripts/Rock.cs", "namespace Other;");
        })));
        Assert.Equal("it holds scripts/Extra.cs, which its hashes do not list", Why(Changed("extra.abypackage", zip => Add(zip, "scripts/Extra.cs", "x"))));
        Assert.Equal("it lists shaders/noise.wgsl, which it does not hold", Why(Changed("lacking.abypackage", zip => zip.GetEntry("shaders/noise.wgsl")!.Delete())));
        Assert.Equal("it holds ../evil.dll, which is nowhere a package keeps a file", Why(Changed("escaping.abypackage", zip => Add(zip, "../evil.dll", "x"))));
        Assert.Equal("it holds notes.txt, which is nowhere a package keeps a file", Why(Changed("beside.abypackage", zip => Add(zip, "notes.txt", "x"))));
        Assert.Equal("it holds rust/src/lib.rs, which its hashes do not list", Why(Changed("rusty.abypackage", zip => Add(zip, "rust/src/lib.rs", "x"))));
        Assert.Equal("it holds no package.files.json", Why(Changed("unhashed.abypackage", zip => zip.GetEntry(PackageFiles.FileName)!.Delete())));
        Assert.StartsWith("it cannot be read as an archive", Why(Write("not.abypackage", "not a zip")), StringComparison.Ordinal);
    }

    /// <summary>A package's Rust, its crate, is carried as its other folders are: written into its archive, hashed, and read back.</summary>
    [Fact]
    public void APackagesRustIsCarriedInItsArchive()
    {
        string folder = Package("acme.rock", "acme.rock");
        Write("acme.rock/rust/Cargo.toml", "[package]\nname = \"acme-rock\"\n");
        Write("acme.rock/rust/src/lib.rs", "pub fn rock() {}");
        string archive = Path.Combine(_root, "rock.abypackage");

        PackageFiles written = PackageArchive.Write(folder, archive);

        Assert.Contains("rust/Cargo.toml", written.Hashes.Keys);
        Assert.Contains("rust/src/lib.rs", written.Hashes.Keys);
        string copy = Path.Combine(_root, "copy");
        PackageArchive.Extract(archive, copy);
        Assert.Equal("pub fn rock() {}", File.ReadAllText(Path.Combine(copy, "rust", "src", "lib.rs")));
        Assert.Equal(written.Hashes, PackageFiles.Read(copy)!.Hashes);
    }

    /// <summary>
    /// A package's native libraries, a folder each by the runtime they are built for, and the licenses
    /// beside them, are carried as its other folders are: written into its archive byte for byte,
    /// hashed, and read back.
    /// </summary>
    [Fact]
    public void APackagesNativeLibrariesAreCarriedInItsArchive()
    {
        string folder = Package("acme.rock", "acme.rock");
        byte[] library = [0x4D, 0x5A, 0x90, 0x00, 0xFF, 0x00, 0x01];
        Directory.CreateDirectory(Path.Combine(folder, "native", "win-x64"));
        File.WriteAllBytes(Path.Combine(folder, "native", "win-x64", "rock.dll"), library);
        Write("acme.rock/native/linux-x64/librock.so", "elf");
        Write("acme.rock/native/LICENSE-Rock.txt", "MIT, the rock's");
        string archive = Path.Combine(_root, "rock.abypackage");

        PackageFiles written = PackageArchive.Write(folder, archive);

        Assert.Equal(["native/LICENSE-Rock.txt", "native/linux-x64/librock.so", "native/win-x64/rock.dll"], written.Hashes.Keys.Where(path => path.StartsWith("native/", StringComparison.Ordinal)));
        string copy = Path.Combine(_root, "copy");
        PackageArchive.Extract(archive, copy);
        Assert.Equal(library, File.ReadAllBytes(Path.Combine(copy, "native", "win-x64", "rock.dll")));
        Assert.Equal(written.Hashes, PackageFiles.Read(copy)!.Hashes);
    }

    /// <summary>
    /// Offer puts a package into the registry at the version its manifest gives, as the editor does
    /// with the engine's own: written where the registry has none; nothing done where it holds it as
    /// it is; written over where its files changed at that version, or the archive there cannot be
    /// read. Add still refuses another archive at a version the registry has.
    /// </summary>
    [Fact]
    public void APackageOfferedIsPutInAtItsVersionAndAgainWhereItChanged()
    {
        string folder = Package("abyss.rock", "abyss.rock", "0.1.0");
        var registry = new PackageRegistry(Path.Combine(_root, "registry"));
        string archive = registry.ArchiveOf("abyss.rock", "0.1.0");

        Assert.Equal((archive, true), registry.Offer(folder));
        Assert.Equal("rock of abyss.rock", ExtractedRock());
        DateTime made = File.GetLastWriteTimeUtc(archive);

        Assert.Equal((archive, false), registry.Offer(folder));
        Assert.Equal(made, File.GetLastWriteTimeUtc(archive));

        Write("abyss.rock/assets/models/rock.glb", "a rounder rock");
        Assert.Equal((archive, true), registry.Offer(folder));
        Assert.Equal("a rounder rock", ExtractedRock());

        Write("abyss.rock/native/win-x64/rock.dll", "built again");
        Assert.Equal((archive, true), registry.Offer(folder));
        Assert.Contains("native/win-x64/rock.dll", PackageArchive.Read(archive).Files.Hashes.Keys);

        File.WriteAllText(archive, "not an archive");
        Assert.Equal((archive, true), registry.Offer(folder));
        Assert.Equal((archive, false), registry.Offer(folder));

        string other = Path.Combine(_root, "other.abypackage");
        Write("abyss.rock/scripts/Rock.cs", "namespace Abyss.Rock; // another");
        PackageArchive.Write(folder, other);
        Assert.Throws<InvalidOperationException>(() => registry.Add(other));

        string ExtractedRock()
        {
            string copy = Path.Combine(_root, "extracted-" + Guid.NewGuid().ToString("N"));
            PackageArchive.Extract(archive, copy);
            return File.ReadAllText(Path.Combine(copy, "assets", "models", "rock.glb"));
        }
    }

    /// <summary>
    /// Export writes a package into the registry as the version given - its manifest given it, the rest of
    /// it as it was, its hashes kept beside it as its original's - and refuses a version the registry has,
    /// or one that is none.
    /// </summary>
    [Fact]
    public void ExportWritesAVersionIntoTheRegistry()
    {
        var registry = new PackageRegistry(Path.Combine(_root, "registry"));
        string folder = Package("game/packages/acme.rock", "acme.rock", "1.0.0", """ "description": "Rocks" /* a comment kept */ """);

        string archive = registry.Export(folder, "1.0.1");

        Assert.Equal(Path.Combine(registry.Folder, "acme.rock", "1.0.1.abypackage"), archive);
        Assert.Equal("1.0.1", PackageManifest.Read(folder).Version);
        Assert.Contains("/* a comment kept */", File.ReadAllText(Path.Combine(folder, "package.json")), StringComparison.Ordinal);
        Assert.Equal(PackageArchive.Read(archive).Files.Hashes, PackageFiles.Read(folder)!.Hashes);
        RegisteredPackage rock = Assert.Single(registry.Packages());
        Assert.Equal(("acme.rock", "1.0.1", "Rocks"), (rock.Id, rock.Newest.Version, rock.Newest.Manifest.Description));

        Assert.Contains("has acme.rock 1.0.1 already", Assert.Throws<InvalidOperationException>(() => registry.Export(folder, "1.0.1")).Message, StringComparison.Ordinal);
        Assert.Contains("no version", Assert.Throws<InvalidOperationException>(() => registry.Export(folder, "1.1")).Message, StringComparison.Ordinal);
        registry.Export(folder, "1.1.0");
        Assert.Equal(["1.0.1", "1.1.0"], Assert.Single(registry.Packages()).Versions.Select(version => version.Version));
    }

    /// <summary>
    /// A file added is copied in, checked, under its id and version; the same file again, or the same files
    /// zipped again in other bytes, is where it is, another of a version the registry has is refused, one
    /// kept that cannot be read is replaced, and what is not one is refused saying why. What lies where its
    /// id and version do not say is left out of the list, and said.
    /// </summary>
    [Fact]
    public void AFileAddedIsCheckedAndKeptByItsVersion()
    {
        var registry = new PackageRegistry(Path.Combine(_root, "registry"));
        string archive = Path.Combine(_root, "sent", "acme.rock-2.0.0.abypackage");
        PackageArchive.Write(Package("made/acme.rock", "acme.rock", "2.0.0"), archive);

        string added = registry.Add(archive);
        Assert.Equal(registry.ArchiveOf("acme.rock", "2.0.0"), added);
        Assert.Equal(added, registry.Add(archive));

        // The same files zipped again by another tool, in other bytes: the same version.
        byte[] kept = File.ReadAllBytes(added);
        string rezipped = Path.Combine(_root, "sent", "rezipped.abypackage");
        using (ZipArchive from = ZipFile.OpenRead(archive))
        using (ZipArchive to = ZipFile.Open(rezipped, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in from.Entries.Reverse())
            {
                ZipArchiveEntry copy = to.CreateEntry(entry.FullName, CompressionLevel.NoCompression);
                copy.LastWriteTime = DateTimeOffset.Now;
                using Stream read = entry.Open();
                using Stream write = copy.Open();
                read.CopyTo(write);
            }
        }

        Assert.NotEqual(kept, File.ReadAllBytes(rezipped));
        Assert.Equal(added, registry.Add(rezipped));
        Assert.Equal(kept, File.ReadAllBytes(added));

        string other = Path.Combine(_root, "sent", "other.abypackage");
        PackageArchive.Write(Package("remade/acme.rock", "acme.rock", "2.0.0", """ "description": "another" """), other);
        Assert.Contains("another acme.rock 2.0.0", Assert.Throws<InvalidOperationException>(() => registry.Add(other)).Message, StringComparison.Ordinal);
        Assert.Throws<FormatException>(() => registry.Add(Write("sent/broken.abypackage", "no zip")));

        // One kept that can no longer be read is replaced by a good one.
        File.WriteAllText(added, "broken on the disk");
        Assert.Equal(added, registry.Add(other));
        Assert.Equal("another", PackageArchive.Read(added).Manifest.Description);

        File.Copy(archive, Path.Combine(registry.Folder, "acme.rock", "9.9.9.abypackage"));
        List<string> refused = [];
        Assert.Equal(["2.0.0"], Assert.Single(registry.Packages(refused.Add)).Versions.Select(version => version.Version));
        Assert.Equal($"acme.rock{Path.DirectorySeparatorChar}9.9.9.abypackage is acme.rock 2.0.0, and the registry keeps a version at acme.rock/2.0.0.abypackage", Assert.Single(refused));
        Assert.Empty(new PackageRegistry(Path.Combine(_root, "nowhere")).Packages());
    }

    /// <summary>
    /// A package is installed into the game as its folder in its packages, its original's hashes beside it,
    /// with each package it needs that the game has not, the newest the registry has that its range takes;
    /// one the game has that its range takes is left as it is.
    /// </summary>
    [Fact]
    public void APackageIsInstalledWithWhatItNeeds()
    {
        var registry = new PackageRegistry(Path.Combine(_root, "registry"));
        foreach (string version in (string[])["1.0.0", "1.3.0", "2.0.0"])
        {
            registry.Export(Package($"made/math-{version}", "acme.math", "0.0.1"), version);
        }

        registry.Export(Package("made/noise", "acme.noise", "0.0.1", """ "dependencies": { "acme.math": "^1.0" } """), "1.0.0");
        registry.Export(Package("made/physics", "acme.physics", "0.0.1", """ "dependencies": { "acme.noise": "~1.0.0", "acme.math": "^1.2.0" } """), "1.2.0");
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);

        // Planned first, with nothing written: what an install will add, at the versions it will.
        Assert.Equal(
            [("acme.math", "1.3.0"), ("acme.noise", "1.0.0"), ("acme.physics", "1.2.0")],
            registry.PlanInstall("acme.physics", "1.2.0", home).Select(planned => (planned.Manifest.Id, planned.Version)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(home));

        Assert.Equal(["acme.math", "acme.noise", "acme.physics"], registry.Install("acme.physics", "1.2.0", home));

        IReadOnlyList<InstalledPackage> installed = GamePackages.In(home);
        Assert.Equal([("acme.math", "1.3.0"), ("acme.noise", "1.0.0"), ("acme.physics", "1.2.0")], installed.Select(package => (package.Manifest.Id, package.Manifest.Version)));
        string physics = Path.Combine(home, "packages", "acme.physics");
        Assert.Equal(PackageFiles.Of(physics).Hashes, PackageFiles.Read(physics)!.Hashes);
        Assert.False(Directory.Exists(Path.Combine(home, "obj", "installing", "acme.physics")), "moved, not copied");

        // What it needs the game has already: left as it is.
        Directory.Delete(physics, recursive: true);
        Assert.Equal(["acme.physics"], registry.Install("acme.physics", "1.2.0", home));
        Assert.Contains("has acme.physics already", Assert.Throws<InvalidOperationException>(() => registry.Install("acme.physics", "1.2.0", home)).Message, StringComparison.Ordinal);
    }

    /// <summary>Nothing is installed where anything of it cannot be: a version the registry has not, one needed it has none of that takes, one the game has that its range does not take.</summary>
    [Fact]
    public void NothingIsInstalledWhereAnythingOfItCannotBe()
    {
        var registry = new PackageRegistry(Path.Combine(_root, "registry"));
        registry.Export(Package("made/math", "acme.math", "0.0.1"), "1.0.0");
        registry.Export(Package("made/physics", "acme.physics", "0.0.1", """ "dependencies": { "acme.math": "^2.0.0" } """), "1.0.0");
        registry.Export(Package("made/ragdoll", "acme.ragdoll", "0.0.1", """ "dependencies": { "acme.math": "^1.0.0", "acme.cloth": "^1.0.0" } """), "1.0.0");
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);

        Assert.Equal("the registry has no acme.physics 9.0.0", Assert.Throws<InvalidOperationException>(() => registry.Install("acme.physics", "9.0.0", home)).Message);
        Assert.Equal("acme.physics needs acme.math ^2.0.0, and the registry has no version of it that takes", Assert.Throws<InvalidOperationException>(() => registry.Install("acme.physics", "1.0.0", home)).Message);
        Assert.Equal("acme.ragdoll needs acme.cloth ^1.0.0, and the registry has no version of it that takes", Assert.Throws<InvalidOperationException>(() => registry.Install("acme.ragdoll", "1.0.0", home)).Message);
        Assert.Empty(GamePackages.In(home));

        registry.Install("acme.math", "1.0.0", home);
        Assert.Equal(
            "acme.physics needs acme.math ^2.0.0, and the game has acme.math 1.0.0, which that does not take: update it first",
            Assert.Throws<InvalidOperationException>(() => registry.Install("acme.physics", "1.0.0", home)).Message);
        Assert.Equal(["acme.math"], GamePackages.In(home).Select(package => package.Manifest.Id));
    }
}
