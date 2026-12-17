using Abyss.Core;

namespace Abyss.Tooling.Tests;

/// <summary>
/// What a game's build does first (dotnet/build/AbyssRestorePackages.cs): each package
/// settings/packages.json lists that the game's packages folder is missing put back from the
/// registry, checked; an engine package nobody changed moved to the version listed, in place; one
/// changed, or one git keeps, left as it is and said; a version no registry has, or an archive whose
/// files are not those it names, stopping the build.
/// </summary>
public sealed class PackageRestoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-restore-" + Guid.NewGuid().ToString("N"));

    public PackageRestoreTests()
    {
        foreach ((string version, bool more) in (ReadOnlySpan<(string, bool)>)[("1.0.0", false), ("1.1.0", true)])
        {
            string made = Path.Combine(_root, "made", version);
            Write(made, "package.json", """{ "abyssPackage": 1, "id": "abyss.rocks", "version": "0.0.1" }""");
            Write(made, "scripts/Rock.cs", $"namespace Abyss.Rocks; // {version}");
            Write(made, "scripts/Old.cs", "namespace Abyss.Rocks; // only in 1.0.0");
            if (more)
            {
                File.Delete(Path.Combine(made, "scripts", "Old.cs"));
                Write(made, "assets/pebble.txt", "pebble");
            }

            Registry.Export(made, version);
        }
    }

    private string RegistryFolder => Path.Combine(_root, "registry");

    private PackageRegistry Registry => new(RegistryFolder);

    private string Game => Path.Combine(_root, "game");

    private string Package => Path.Combine(Game, "packages", "abyss.rocks");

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

    private static void Write(string folder, string path, string text)
    {
        string full = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private void List(string id, string version, string from = "abyss") =>
        Write(Game, "settings/packages.json", $$"""{ "abyssPackages": 1, "packages": { "{{id}}": { "version": "{{version}}", "from": "{{from}}" } } }""");

    /// <summary>The restore, from the website given, trusting the tests' key alone.</summary>
    private AbyssPackageRestore.Outcome Restore(AbyssPackageRestore.Website? website = null) =>
        AbyssPackageRestore.Restore(Game, RegistryFolder, website, [TestSigning.PublicKey]);

    /// <summary>A game with no list has nothing done; one whose listed packages it has as listed, nothing either.</summary>
    [Fact]
    public void NothingIsDoneWhereTheGameHasWhatItLists()
    {
        Directory.CreateDirectory(Game);
        AbyssPackageRestore.Outcome none = Restore();
        Assert.Empty(none.Done.Concat(none.Warnings).Concat(none.Errors));

        Registry.Install("abyss.rocks", "1.0.0", Game);
        AbyssPackageRestore.Outcome kept = Restore();
        Assert.Empty(kept.Done.Concat(kept.Warnings).Concat(kept.Errors));
    }

    /// <summary>
    /// The two build tasks that read packages carry the same JSON reader and the same rule for an id,
    /// as a task MSBuild compiles from a file of its own shares no code with another: what is fixed
    /// in one is fixed in both.
    /// </summary>
    [Fact]
    public void TheBuildTasksReadPackagesAlike()
    {
        string build = Path.Combine(Repository(), "dotnet", "build");
        string restore = File.ReadAllText(Path.Combine(build, "AbyssRestorePackages.cs"));
        string write = File.ReadAllText(Path.Combine(build, "AbyssWritePackageProjects.cs"));
        foreach (string first in (string[])["    private sealed class Json", "    private static bool IsId(string id)"])
        {
            Assert.Equal(Member(restore, first), Member(write, first));
        }
    }

    /// <summary>
    /// The tool that publishes the engine's packages packs every folder a package carries, its docs too, as Export
    /// does: it writes the archive again rather than build anything of the engine, so a folder added to a package is
    /// added there too.
    /// </summary>
    [Fact]
    public void ThePublishToolPacksEveryFolderAPackageCarries()
    {
        string[] lines = File.ReadAllText(Path.Combine(Repository(), "tools", "publish-package.cs")).ReplaceLineEndings("\n").Split('\n');
        string line = lines.Single(each => each.StartsWith("string[] folders = [", StringComparison.Ordinal));
        string[] folders = [.. line["string[] folders = [".Length..line.LastIndexOf(']')].Split(',').Select(folder => folder.Trim().Trim('"'))];
        Assert.Equal(PackagePath.Folders, folders);
        Assert.Contains($"string docs = \"{PackagePath.Docs}\";", lines);
    }

    /// <summary>A member of a file, from its first line to the brace that closes it at its indent.</summary>
    private static string Member(string text, string first)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        int start = Array.IndexOf(lines, first);
        Assert.True(start >= 0, $"no {first.Trim()}");
        return string.Join("\n", lines[start..(Array.IndexOf(lines, "    }", start) + 1)]);
    }

    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("the repository was not found above the tests");
    }

    /// <summary>A package whose id has a hyphen, as an id may, is put back as any other is.</summary>
    [Fact]
    public void APackageWhoseIdHasAHyphenIsPutBack()
    {
        string made = Path.Combine(_root, "made", "fx");
        Write(made, "package.json", """{ "abyssPackage": 1, "id": "acme.fx-pack", "version": "0.0.1" }""");
        Write(made, "scripts/Fx.cs", "namespace Acme.FxPack;");
        Registry.Export(made, "1.0.0");
        List("acme.fx-pack", "1.0.0");

        AbyssPackageRestore.Outcome outcome = Restore();
        Assert.Empty(outcome.Errors);
        Assert.Equal(["put back acme.fx-pack 1.0.0 from the registry, as settings/packages.json lists it"], outcome.Done);
        Assert.True(File.Exists(Path.Combine(Game, "packages", "acme.fx-pack", "scripts", "Fx.cs")));
    }

    /// <summary>A listed package missing from the game's packages folder is put back as the registry has it, with its hashes, and said; one listed as made in the project, too, where a registry has it.</summary>
    [Fact]
    public void AListedPackageMissingIsPutBack()
    {
        List("abyss.rocks", "1.1.0");
        AbyssPackageRestore.Outcome outcome = Restore();

        Assert.Empty(outcome.Errors);
        Assert.Equal(["put back abyss.rocks 1.1.0 from the registry, as settings/packages.json lists it"], outcome.Done);
        Assert.Equal("namespace Abyss.Rocks; // 1.1.0", File.ReadAllText(Path.Combine(Package, "scripts", "Rock.cs")));
        Assert.False(PackageFiles.ChangesOf(Package)!.Any, "as installed, its hashes beside it");
        Assert.False(Directory.Exists(Path.Combine(Game, "obj", "restoring")) && Directory.EnumerateFileSystemEntries(Path.Combine(Game, "obj", "restoring")).Any(), "nothing left in obj");

        // A folder a build left without its manifest is written into.
        Directory.Delete(Package, recursive: true);
        Write(Package, "Abyss.Rocks.csproj", "<Project />");
        Assert.Single(Restore().Done);
        Assert.True(File.Exists(Path.Combine(Package, "package.json")));
    }

    /// <summary>
    /// A package with a file in every folder a package carries (<see cref="PackagePath.Folders"/>) - its Java for
    /// Android and its Swift for iOS among them - is put back whole: the build's own list of them is the packer's.
    /// </summary>
    [Fact]
    public void EveryFolderAPackageCarriesIsPutBack()
    {
        string made = Path.Combine(_root, "made", "everything");
        Write(made, "package.json", """{ "abyssPackage": 1, "id": "acme.everything", "version": "0.0.1" }""");
        foreach (string folder in PackagePath.Folders)
        {
            Write(made, $"{folder}/inner/{folder}.txt", folder);
        }

        Registry.Export(made, "1.0.0");
        List("acme.everything", "1.0.0");

        AbyssPackageRestore.Outcome outcome = Restore();
        Assert.Empty(outcome.Errors);
        Assert.All(PackagePath.Folders, folder => Assert.Equal(folder, File.ReadAllText(Path.Combine(Game, "packages", "acme.everything", folder, "inner", folder + ".txt"))));
    }

    /// <summary>
    /// A package's docs, the pictures its README shows, stay in its archive: it is put back without them, its hashes
    /// beside it those of what was put back, so the copy is as installed, as the editor's install leaves it.
    /// </summary>
    [Fact]
    public void APackagesDocsAreNotPutBack()
    {
        string made = Path.Combine(_root, "made", "pictured");
        Write(made, "package.json", """{ "abyssPackage": 1, "id": "acme.pictured", "version": "0.0.1" }""");
        Write(made, "README.md", "![Overview](docs/overview.png)");
        Write(made, "docs/overview.png", "a picture");
        Write(made, "scripts/Pictured.cs", "namespace Acme.Pictured;");
        Registry.Export(made, "1.0.0");
        List("acme.pictured", "1.0.0");

        AbyssPackageRestore.Outcome outcome = Restore();
        Assert.Empty(outcome.Errors);
        string copy = Path.Combine(Game, "packages", "acme.pictured");
        Assert.True(File.Exists(Path.Combine(copy, "README.md")));
        Assert.False(Directory.Exists(Path.Combine(copy, "docs")));
        Assert.Equal(["README.md", "package.json", "scripts/Pictured.cs"], PackageFiles.Read(copy)!.Hashes.Keys);
        Assert.False(PackageFiles.ChangesOf(copy)!.Any);
        Assert.Empty(Restore().Done);
    }

    /// <summary>An engine package nobody changed, at another version than listed, is moved to the version listed in place: a file the version has not deleted, one it adds written.</summary>
    [Fact]
    public void AnUnchangedEnginePackageIsMovedToTheListedVersion()
    {
        Registry.Install("abyss.rocks", "1.0.0", Game);
        List("abyss.rocks", "1.1.0");

        AbyssPackageRestore.Outcome outcome = Restore();

        Assert.Empty(outcome.Errors);
        Assert.Equal(["moved abyss.rocks from 1.0.0 to 1.1.0, as settings/packages.json lists it"], outcome.Done);
        Assert.Equal("1.1.0", PackageManifest.Read(Package).Version);
        Assert.False(File.Exists(Path.Combine(Package, "scripts", "Old.cs")));
        Assert.Equal("pebble", File.ReadAllText(Path.Combine(Package, "assets", "pebble.txt")));
        Assert.False(PackageFiles.ChangesOf(Package)!.Any);

        // And back, the folder 1.1.0 added left empty taken out.
        List("abyss.rocks", "1.0.0");
        Assert.Single(Restore().Done);
        Assert.False(Directory.Exists(Path.Combine(Package, "assets")));
        Assert.True(File.Exists(Path.Combine(Package, "scripts", "Old.cs")));
    }

    /// <summary>A changed copy at another version than listed is kept as it is and said; so is one listed as the person's own, which git keeps.</summary>
    [Fact]
    public void AChangedCopyOrOneGitKeepsIsLeftAsItIs()
    {
        Registry.Install("abyss.rocks", "1.0.0", Game);
        File.AppendAllText(Path.Combine(Package, "scripts", "Rock.cs"), " // mine");
        List("abyss.rocks", "1.1.0");

        AbyssPackageRestore.Outcome changed = Restore();
        Assert.Empty(changed.Done.Concat(changed.Errors));
        Assert.Equal(["abyss.rocks here is 1.0.0, changed, and settings/packages.json lists 1.1.0: your changed copy is kept as it is; update it in the Package Manager"], changed.Warnings);
        Assert.Equal("1.0.0", PackageManifest.Read(Package).Version);

        // A file added is a change too.
        File.WriteAllText(Path.Combine(Package, "scripts", "Rock.cs"), "namespace Abyss.Rocks; // 1.0.0");
        File.WriteAllText(Path.Combine(Package, "scripts", "Extra.cs"), "namespace Abyss.Rocks; // mine");
        Assert.Single(Restore().Warnings);
        Assert.Equal("1.0.0", PackageManifest.Read(Package).Version);
        File.Delete(Path.Combine(Package, "scripts", "Extra.cs"));

        // And one deleted.
        string old = Path.Combine(Package, "scripts", "Old.cs");
        string oldText = File.ReadAllText(old);
        File.Delete(old);
        Assert.Single(Restore().Warnings);
        Assert.Equal("1.0.0", PackageManifest.Read(Package).Version);
        File.WriteAllText(old, oldText);

        List("abyss.rocks", "1.1.0", from: "assets");
        AbyssPackageRestore.Outcome kept = Restore();
        Assert.Equal(["abyss.rocks here is 1.0.0, and settings/packages.json lists 1.1.0: the copy here is kept, as git keeps it"], kept.Warnings);
        Assert.Equal("1.0.0", PackageManifest.Read(Package).Version);

        // A copy keeping no hashes is not known to be unchanged.
        File.Delete(Path.Combine(Package, PackageFiles.FileName));
        List("abyss.rocks", "1.1.0");
        Assert.Single(Restore().Warnings);
        Assert.Equal("1.0.0", PackageManifest.Read(Package).Version);
    }

    /// <summary>A version no registry has stops the build, saying what to do, for a missing package and for one to be moved; nothing is written.</summary>
    [Fact]
    public void AVersionNoRegistryHasStopsTheBuild()
    {
        List("abyss.rocks", "9.9.9");
        AbyssPackageRestore.Outcome missing = Restore();
        Assert.Equal(
            [$"settings/packages.json lists abyss.rocks 9.9.9, the game's packages folder has no abyss.rocks, and the registry at {RegistryFolder} has no abyss.rocks 9.9.9: open the game in an editor that offers that version, or name a registry that has it with AbyssRegistry"],
            missing.Errors);
        Assert.False(Directory.Exists(Package));

        List("acme.rocks", "1.0.0", from: "project");
        Assert.EndsWith(": add that version to the registry, or put the package's folder back, as git keeps it", Assert.Single(Restore().Errors), StringComparison.Ordinal);

        Registry.Install("abyss.rocks", "1.0.0", Game);
        List("abyss.rocks", "9.9.9");
        Assert.StartsWith("settings/packages.json lists abyss.rocks 9.9.9, the copy here is 1.0.0, and the registry at ", Assert.Single(Restore().Errors), StringComparison.Ordinal);
        Assert.Equal("1.0.0", PackageManifest.Read(Package).Version);
    }

    /// <summary>An archive whose files are not those its hashes name, or that holds a path no package carries, puts nothing back and stops the build.</summary>
    [Fact]
    public void AnArchiveNotAsItSaysPutsNothingBack()
    {
        string archive = Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage");
        using (var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Update))
        {
            zip.GetEntry("scripts/Rock.cs")!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("scripts/Rock.cs").Open());
            writer.Write("namespace Abyss.Rocks; // tampered");
        }

        List("abyss.rocks", "1.1.0");
        Assert.EndsWith("its files are not those its package.files.json names", Assert.Single(Restore().Errors), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Package));

        using (var zip = System.IO.Compression.ZipFile.Open(Path.Combine(RegistryFolder, "abyss.rocks", "1.0.0.abypackage"), System.IO.Compression.ZipArchiveMode.Update))
        {
            using var writer = new StreamWriter(zip.CreateEntry("../outside.txt").Open());
            writer.Write("out");
        }

        List("abyss.rocks", "1.0.0");
        Assert.EndsWith("it holds ../outside.txt, which no package carries", Assert.Single(Restore().Errors), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Game, "packages", "outside.txt")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(Game, "obj", "restoring")));
    }

    /// <summary>A list that cannot be read, or names what is not a package's id or a version, stops the build before anything is put back.</summary>
    [Theory]
    [InlineData("""{ "packages": {} }""", "it does not say which version of a package list it is")]
    [InlineData("""{ "abyssPackages": 2, "packages": {} }""", "which a later editor wrote")]
    [InlineData("""{ "abyssPackages": 1, "packages": { "../evil": { "version": "1.0.0", "from": "abyss" } } }""", "\"../evil\" is not a package's id")]
    [InlineData("""{ "abyssPackages": 1, "packages": { "abyss.rocks": { "version": "../1.0.0", "from": "abyss" } } }""", "abyss.rocks has no version it can be put back at")]
    [InlineData("""{ "abyssPackages": 1, "packages": { "abyss.rocks": { "version": "1.0.0", "from": "shop" } } }""", "came from \"shop\"")]
    [InlineData("""{ "abyssPackages": 1, """, "settings/packages.json cannot be read")]
    public void AListThatCannotBeReadStopsTheBuild(string list, string said)
    {
        Write(Game, "settings/packages.json", list);
        Assert.Contains(said, Assert.Single(Restore().Errors), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Package));
    }

    /// <summary>
    /// A version the registry has not is downloaded into it from the website first, all asked for at once
    /// with the token given, checked, said, and put back from there as any other.
    /// </summary>
    [Fact]
    public void AVersionTheRegistryHasNot_IsDownloadedFromTheWebsite_AndPutBack()
    {
        var website = new Website(Registry);
        File.Move(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage"), website.Keep("abyss.rocks", "1.1.0"));
        List("abyss.rocks", "1.1.0");

        AbyssPackageRestore.Outcome outcome = Restore(website.Of("abyss_pat_ci"));
        Assert.Empty(outcome.Errors);
        Assert.Equal(
            ["downloaded abyss.rocks 1.1.0 from abyss.test into the registry", "put back abyss.rocks 1.1.0 from the registry, as settings/packages.json lists it"],
            outcome.Done);
        Assert.Equal("1.1.0", PackageManifest.Read(Package).Version);
        Assert.True(File.Exists(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage")));
        Assert.Equal(("""{"packages":[{"id":"abyss.rocks","version":"1.1.0"}]}""", "Bearer abyss_pat_ci"), (website.Asked.Single(), website.Authorization));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(RegistryFolder, "abyss.rocks"), "*.download"));

        // Asked as nobody, the engine's are given as they are.
        Directory.Delete(Package, recursive: true);
        File.Move(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage"), website.Keep("abyss.rocks", "1.1.0"), overwrite: true);
        Assert.Empty(Restore(website.Of(null)).Errors);
        Assert.Null(website.Authorization);
    }

    /// <summary>Nothing is asked of the website where the registry has each version listed, nor for a package made in the game.</summary>
    [Fact]
    public void TheWebsiteIsAskedOnlyForWhatTheRegistryHasNot()
    {
        var website = new Website(Registry);
        List("abyss.rocks", "1.1.0");
        Assert.Single(Restore(website.Of("abyss_pat_ci")).Done);

        List("acme.rocks", "1.0.0", from: "project");
        Assert.EndsWith(": add that version to the registry, or put the package's folder back, as git keeps it", Assert.Single(Restore(website.Of("abyss_pat_ci")).Errors), StringComparison.Ordinal);

        // An engine package changed here at another version is kept as it is: nothing to download for it.
        File.Delete(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage"));
        Directory.Delete(Package, recursive: true);
        Registry.Install("abyss.rocks", "1.0.0", Game);
        File.AppendAllText(Path.Combine(Package, "scripts", "Rock.cs"), "// mine");
        List("abyss.rocks", "1.1.0");
        Assert.Contains("your changed copy is kept as it is", Assert.Single(Restore(website.Of("abyss_pat_ci")).Warnings), StringComparison.Ordinal);
        Assert.Empty(website.Asked);
    }

    /// <summary>A version the website will not give stops the build, saying why and what to do; the rest is done as ever.</summary>
    [Fact]
    public void AVersionTheWebsiteWillNotGive_StopsTheBuild_SayingWhy()
    {
        var website = new Website(Registry) { Refusing = ("NotOwned", "You do not own Acme Rocks.") };
        Write(Game, "settings/packages.json", """{ "abyssPackages": 1, "packages": { "abyss.rocks": { "version": "1.0.0", "from": "abyss" }, "acme.rocks": { "version": "2.0.0", "from": "assets" } } }""");

        AbyssPackageRestore.Outcome outcome = Restore(website.Of("abyss_pat_ci"));
        Assert.Equal(["put back abyss.rocks 1.0.0 from the registry, as settings/packages.json lists it"], outcome.Done);
        Assert.Equal(
            [$"settings/packages.json lists acme.rocks 2.0.0, the game's packages folder has no acme.rocks, and the registry at {RegistryFolder} has no acme.rocks 2.0.0: abyss.test would not give it: You do not own Acme Rocks. (sign in in the editor as an account that owns it, or set ABYSS_REGISTRY_TOKEN to such an account's token); else add that version to the registry, or put the package's folder back, as git keeps it"],
            outcome.Errors);
        Assert.Equal("""{"packages":[{"id":"acme.rocks","version":"2.0.0"}]}""", website.Asked.Single());
    }

    /// <summary>A file not as the website signed it is not kept, and stops the build; a website that cannot be reached, or does not take the token, too.</summary>
    [Fact]
    public void AFileNotAsSigned_OrAWebsiteNotReached_PutsNothingBack()
    {
        var website = new Website(Registry) { Corrupt = true };
        File.Move(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage"), website.Keep("abyss.rocks", "1.1.0"));
        List("abyss.rocks", "1.1.0");
        Assert.Contains("abyss.rocks 1.1.0 could not be downloaded from abyss.test (it is not the file the website said: not downloaded whole)", Assert.Single(Restore(website.Of("abyss_pat_ci")).Errors), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage")));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(RegistryFolder, "abyss.rocks"), "*.download"));
        Assert.False(Directory.Exists(Package));

        website.Corrupt = false;
        website.Offline = true;
        Assert.Contains("abyss.test cannot be reached", Assert.Single(Restore(website.Of("abyss_pat_ci")).Errors), StringComparison.Ordinal);

        website.Offline = false;
        website.Unauthorized = true;
        Assert.Contains("abyss.test does not take the access token it was asked with (The access token was revoked.): sign in again in the editor, or set another ABYSS_REGISTRY_TOKEN", Assert.Single(Restore(website.Of("abyss_pat_ci")).Errors), StringComparison.Ordinal);
    }

    /// <summary>
    /// A file the website did not sign, or signed with a key the build does not trust, is not kept, and stops the
    /// build: the file comes from where files are kept, not from the website.
    /// </summary>
    [Fact]
    public void AFileTheWebsiteDidNotSign_IsNotKept()
    {
        var website = new Website(Registry) { SignsWith = null };
        File.Move(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage"), website.Keep("abyss.rocks", "1.1.0"));
        List("abyss.rocks", "1.1.0");
        Assert.Contains("abyss.rocks 1.1.0 could not be downloaded from abyss.test (the website did not sign it)", Assert.Single(Restore(website.Of(null)).Errors), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage")));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(RegistryFolder, "abyss.rocks"), "*.download"));
        Assert.False(Directory.Exists(Package));

        using var other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        website.SignsWith = other;
        Assert.Contains($"(it is signed with a key this build does not trust ({TestSigning.IdOf(other)}))", Assert.Single(Restore(website.Of(null)).Errors), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage")));

        // Signed by the website, as the editor's Store checks it too.
        website.SignsWith = TestSigning.Key;
        Assert.Empty(Restore(website.Of(null)).Errors);
        Assert.True(PackageSignature.Of(Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage"), TestSigning.Signers).IsTrusted);
    }

    /// <summary>
    /// An archive in the registry whose signature a trusted key did not make puts nothing back: its hashes, which
    /// are what is signed, changed after it was signed. One unsigned, the person's own, is put back as ever.
    /// </summary>
    [Fact]
    public void AnArchiveWhoseSignatureDoesNotHold_PutsNothingBack()
    {
        string archive = Path.Combine(RegistryFolder, "abyss.rocks", "1.1.0.abypackage");
        TestSigning.Sign(archive);
        string files;
        using (var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Update))
        {
            System.IO.Compression.ZipArchiveEntry listed = zip.GetEntry("package.files.json")!;
            using (var read = new StreamReader(listed.Open()))
            {
                files = read.ReadToEnd();
            }

            listed.Delete();
            using var write = new StreamWriter(zip.CreateEntry("package.files.json").Open());
            write.Write(files.Replace("\n  }", ",\n    \"README.md\": \"" + new string('0', 64) + "\"\n  }", StringComparison.Ordinal));
        }

        List("abyss.rocks", "1.1.0");
        Assert.EndsWith("its signature is not the website's: it was changed after it was signed", Assert.Single(Restore().Errors), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Package));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(Game, "obj", "restoring")));

        // Signed again over what it holds now, the signature holds, and the hashes are what stop it.
        TestSigning.Sign(archive);
        Assert.EndsWith("its files are not those its package.files.json names", Assert.Single(Restore().Errors), StringComparison.Ordinal);
    }

    /// <summary>The website is abyssengine.net unless another is named, asked with the token given, and none at all offline.</summary>
    [Fact]
    public void TheWebsiteIsTheOneNamed_AndNoneOffline()
    {
        Assert.Null(AbyssPackageRestore.WebsiteFor(null, "abyss_pat_ci", "true"));
        Assert.Null(AbyssPackageRestore.WebsiteFor(null, null, " 1 "));
        AbyssPackageRestore.Website named = AbyssPackageRestore.WebsiteFor("http://localhost:5100/", " abyss_pat_ci ", "false")!;
        Assert.Equal((new Uri("http://localhost:5100"), "abyss_pat_ci"), (named.Origin, named.Token));
        Assert.Equal(new Uri("https://abyssengine.net"), AbyssPackageRestore.WebsiteFor("not a site", "abyss_pat_ci", null)!.Origin);
        Assert.Equal(new Uri("https://abyssengine.net"), AbyssPackageRestore.WebsiteFor("ftp://abyss.test", "abyss_pat_ci", null)!.Origin);
    }

    /// <summary>The website, as far as a build's restore goes, and where its files are kept, answering as the real ones do.</summary>
    private sealed class Website(PackageRegistry kept) : HttpMessageHandler
    {
        private readonly PackageRegistry _files = new(kept.Folder + "-website");

        public List<string> Asked { get; } = [];

        public string? Authorization { get; private set; }

        public (string Reason, string Message)? Refusing { get; init; }

        public bool Corrupt { get; set; }

        public bool Offline { get; set; }

        public bool Unauthorized { get; set; }

        /// <summary>The key it signs each file it gives with, as it gives it; none signs nothing.</summary>
        public System.Security.Cryptography.ECDsa? SignsWith { get; set; } = TestSigning.Key;

        /// <summary>Where the website keeps a version's file, its folder made.</summary>
        public string Keep(string id, string version)
        {
            string archive = _files.ArchiveOf(id, version);
            Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
            return archive;
        }

        public AbyssPackageRestore.Website Of(string? token) => new(new Uri("https://abyss.test"), token, this);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline)
            {
                throw new HttpRequestException("No such host is known.");
            }

            Uri uri = request.RequestUri!;
            if (uri.Host == "storage.test")
            {
                byte[] bytes = await File.ReadAllBytesAsync(_files.ArchiveOf(uri.Segments[1].TrimEnd('/'), uri.Segments[2]), cancellationToken);
                if (Corrupt)
                {
                    bytes[^1] ^= 0xFF;
                }

                return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }

            Assert.Equal(("POST", "/api/v1/packages/resolve"), (request.Method.Method, uri.AbsolutePath));
            Authorization = request.Headers.Authorization?.ToString();
            if (Unauthorized)
            {
                return new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized) { Content = new StringContent("""{"status":401,"detail":"The access token was revoked."}""") };
            }

            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Asked.Add(body);
            using System.Text.Json.JsonDocument asked = System.Text.Json.JsonDocument.Parse(body);
            IEnumerable<string> answers = asked.RootElement.GetProperty("packages").EnumerateArray().Select(wanted =>
            {
                string id = wanted.GetProperty("id").GetString()!;
                string version = wanted.GetProperty("version").GetString()!;
                string archive = _files.ArchiveOf(id, version);
                if (Refusing is { } refusing || !File.Exists(archive))
                {
                    (string reason, string message) = Refusing ?? ("VersionNotFound", "No such version.");
                    return $$$"""{"id":"{{{id}}}","version":null,"download":null,"refusal":{"reason":"{{{reason}}}","message":"{{{message}}}","block":null}}""";
                }

                if (SignsWith is { } key)
                {
                    TestSigning.Sign(archive, key);
                }

                string hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(archive)));
                return $$"""{"id":"{{id}}","version":"{{version}}","download":{"url":"https://storage.test/{{id}}/{{version}}","expiresAt":"2026-10-24T00:15:00+00:00","fileName":"{{id}}-{{version}}.abypackage","sizeBytes":{{new FileInfo(archive).Length}},"sha256":"{{hash}}"},"refusal":null}""";
            });
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("[" + string.Join(',', answers) + "]") };
        }
    }

    /// <summary>The registry is the folder given, made whole, where one is; else the editor's.</summary>
    [Fact]
    public void TheRegistryIsTheOneGivenElseTheEditors()
    {
        Assert.Equal(Path.GetFullPath(RegistryFolder), AbyssPackageRestore.RegistryFolder(" " + RegistryFolder + " "));
        // What this machine's editor chose, as EditorPreferences reads it, or the default.
        string preferences = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "editor.json");
        using System.Text.Json.JsonDocument? read = File.Exists(preferences) ? System.Text.Json.JsonDocument.Parse(File.ReadAllText(preferences)) : null;
        string expected = read is not null && read.RootElement.TryGetProperty("registry", out System.Text.Json.JsonElement chosen) && chosen.GetString() is { Length: > 0 } folder
            ? folder
            : PackageRegistry.DefaultFolder;
        Assert.Equal(expected, AbyssPackageRestore.RegistryFolder(null));
        Assert.Equal(expected, AbyssPackageRestore.RegistryFolder("  "));
    }
}
