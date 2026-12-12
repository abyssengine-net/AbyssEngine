using System.Diagnostics;
using System.Text.Json;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Cargo workspace a game's build writes for its Rust and its packages', before anything is
/// built: its members, the engine's dependencies where the engine is, each package's crate offered
/// by its name, the library's crate naming every crate, the engine's lock to start from, the engine's
/// toolchain named beside it and over the build's own crates; read by cargo without a warning; none
/// for a game with no Rust, and a workspace or a toolchain that is not the build's left alone.
/// </summary>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class RustWorkspaceTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-rust-workspace-" + Guid.NewGuid().ToString("N"));

    public RustWorkspaceTests()
    {
        Directory.CreateDirectory(_game);
        Write("Rusty Game.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <RootNamespace>Rusty.Game</RootNamespace>
              </PropertyGroup>
              <Import Project="{Path.Combine(Repository(), "dotnet", "build", "Abyss.Game.targets")}" />
            </Project>
            """);
    }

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

    /// <summary>
    /// The game's crate and two packages', whose ids spell one name, are the workspace's members with
    /// the library's crate; the engine's dependencies are named where the engine is, its profile and
    /// edition with them, and each package's crate by its name; the library's crate names each crate
    /// once; the engine's lock is the game's to start from; and the library is named for the folder.
    /// </summary>
    [Fact]
    public void TheGamesCratesAndItsPackagesAreOneWorkspace()
    {
        Crate("rust", "rusty-game");
        Package("acme.mini-x", "acme-mini");
        Package("acme.mini.x", "acme-mini-two");
        Write("packages/acme.empty/package.json", """{ "abyssPackage": 1, "id": "acme.empty", "version": "1.0.0" }""");
        Write("packages/not.a.package/rust/Cargo.toml", "[package]\nname = \"stray\"\n");

        Dictionary<string, string> said = Run();
        Assert.Equal("True", said["AbyssGameRust"], ignoreCase: true);
        string crate = Path.Combine(_game, "obj", "abyss", "rust") + Path.DirectorySeparatorChar;
        Assert.Equal(crate, said["AbyssGameCrate"]);
        string library = "abyss_game_" + Path.GetFileName(_game).Replace('-', '_');
        Assert.Equal(library, said["AbyssGameLibrary"]);

        string workspace = Read("Cargo.toml");
        string engine = Path.Combine(Repository(), "rust").Replace('\\', '/');
        Assert.StartsWith("# The workspace of the game's Rust, written by the engine's build each time the game builds.\n", workspace, StringComparison.Ordinal);
        Assert.Contains("resolver = \"3\"\nmembers = [\"obj/abyss/rust\", \"rust\", \"packages/acme.mini-x/rust\", \"packages/acme.mini.x/rust\"]\n", workspace, StringComparison.Ordinal);
        Assert.Contains("[workspace.package]\nedition = \"2024\"\nrust-version = ", workspace, StringComparison.Ordinal);
        Assert.Contains($"abyss-ffi = {{ path = \"{engine}/crates/abyss-ffi\", default-features = false }}", workspace, StringComparison.Ordinal);
        Assert.Contains("bevy_ecs = { version = ", workspace, StringComparison.Ordinal);
        Assert.Contains("acme-mini = { path = \"packages/acme.mini-x/rust\" }\nacme-mini-two = { path = \"packages/acme.mini.x/rust\" }\n", workspace, StringComparison.Ordinal);
        Assert.Contains("\n[workspace.lints.cargo]\n", workspace, StringComparison.Ordinal);
        Assert.Contains("\n[profile.release]\nopt-level = 3\n", workspace, StringComparison.Ordinal);

        // Not the profile of an engine's crate no game's build has, nor the comment above it.
        Assert.Contains("\n[profile.dev]\n", workspace, StringComparison.Ordinal);
        Assert.Contains("[profile.dev.package.abyss-jolt]", File.ReadAllText(Path.Combine(Repository(), "rust", "Cargo.toml")), StringComparison.Ordinal);
        Assert.DoesNotContain("[profile.dev.package.abyss-jolt]", workspace, StringComparison.Ordinal);
        Assert.DoesNotContain("Jolt", workspace, StringComparison.Ordinal);
        Assert.DoesNotContain("stray", workspace, StringComparison.Ordinal);
        Assert.DoesNotContain("abyss-bench", workspace.Split("[workspace.dependencies]")[0], StringComparison.Ordinal);

        string manifest = Read("obj/abyss/rust/Cargo.toml");
        Assert.Contains($"name = \"{library.Replace('_', '-')}\"", manifest, StringComparison.Ordinal);
        Assert.Contains("edition.workspace = true\nrust-version.workspace = true\n", manifest, StringComparison.Ordinal);
        Assert.Contains("\n[lints]\nworkspace = true\n", manifest, StringComparison.Ordinal);
        Assert.Contains($"[lib]\nname = \"{library}\"\npath = \"lib.rs\"\ncrate-type = [\"cdylib\", \"rlib\"]\n", manifest, StringComparison.Ordinal);
        Assert.Contains(
            "abyss-ffi = { workspace = true }\n" +
            "game = { path = \"../../../rust\", package = \"rusty-game\" }\n" +
            "package_acme_mini_x = { path = \"../../../packages/acme.mini-x/rust\", package = \"acme-mini\" }\n" +
            "package_acme_mini_x_2 = { path = \"../../../packages/acme.mini.x/rust\", package = \"acme-mini-two\" }\n",
            manifest,
            StringComparison.Ordinal);
        Assert.EndsWith("use abyss_ffi as _;\nuse game as _;\nuse package_acme_mini_x as _;\nuse package_acme_mini_x_2 as _;\n", Read("obj/abyss/rust/lib.rs"), StringComparison.Ordinal);

        // Lines ended as cargo ends them: a Windows checkout of the engine's may end them Windows' way.
        Assert.Equal(File.ReadAllText(Path.Combine(Repository(), "rust", "Cargo.lock")).ReplaceLineEndings("\n"), Read("Cargo.lock").ReplaceLineEndings("\n"));

        // The engine's toolchain beside the workspace, and over the crates the build writes in obj.
        Assert.Equal(Toolchain(), Read("rust-toolchain.toml"));
        Assert.Equal(Toolchain(), Read("obj/rust-toolchain.toml"));
    }

    /// <summary>
    /// Cargo reads the workspace written for a crate as the editor makes one and a package's that
    /// names each crate of the engine's offered by its path, and the engine's own, without a warning:
    /// none for each of the engine's dependencies no crate names, none for a crate that does not
    /// inherit the workspace's lints, and none for a field no crate inherits.
    /// </summary>
    [Fact]
    public void CargoReadsTheWorkspaceWithoutAWarning()
    {
        Write("rust/Cargo.toml", RustCrateTemplate.Manifest("rusty-game"));
        Write("rust/src/lib.rs", RustCrateTemplate.Library("rusty-game"));
        string[] engines = File.ReadAllText(Path.Combine(Repository(), "rust", "Cargo.toml")).ReplaceLineEndings("\n")
            .Split("\n[workspace.dependencies]\n")[1].Split("\n[")[0].Split('\n')
            .Where(line => line.Contains(" path = ", StringComparison.Ordinal))
            .Select(line => line.Split('=')[0].Trim())
            .ToArray();
        Assert.Contains("abyss-core", engines);
        Write("packages/acme.all/package.json", """{ "abyssPackage": 1, "id": "acme.all", "version": "1.0.0" }""");
        Write("packages/acme.all/rust/Cargo.toml", "[package]\nname = \"acme-all\"\nversion = \"0.1.0\"\nedition.workspace = true\n\n[dependencies]\n"
            + string.Concat(engines.Select(name => name + " = { workspace = true }\n")) + "\n[lints]\nworkspace = true\n");
        Write("packages/acme.all/rust/src/lib.rs", string.Empty);
        Run();

        foreach (string folder in (string[])[_game, Path.Combine(Repository(), "rust")])
        {
            // Cargo warns of a workspace's manifests as it reads them, before it resolves or downloads
            // anything; offline, a machine without every platform's crates stops at a download after.
            (int exit, string said) = Cargo(folder, "fetch", "--offline");
            Assert.True(exit == 0 || said.Contains("--offline", StringComparison.Ordinal), said);
            Assert.False(said.Contains("warning", StringComparison.Ordinal), said);
        }
    }

    /// <summary>
    /// A toolchain the game names itself, in rust-toolchain.toml or in its old name rust-toolchain,
    /// is the game's choice: never written over, and kept once its Rust is gone; the build's own
    /// goes with the workspace.
    /// </summary>
    [Fact]
    public void AToolchainTheGameNamesIsItsOwn()
    {
        Crate("rust", "rusty-game");
        Write("rust-toolchain.toml", "[toolchain]\nchannel = \"nightly\"\n");
        Run();
        Assert.Equal("[toolchain]\nchannel = \"nightly\"\n", Read("rust-toolchain.toml"));
        Assert.Equal(Toolchain(), Read("obj/rust-toolchain.toml"));

        File.Delete(Path.Combine(_game, "rust-toolchain.toml"));
        Write("rust-toolchain", "1.85.0\n");
        Run();
        Assert.False(File.Exists(Path.Combine(_game, "rust-toolchain.toml")));

        File.Delete(Path.Combine(_game, "rust-toolchain"));
        Run();
        Assert.Equal(Toolchain(), Read("rust-toolchain.toml"));

        Write("rust-toolchain.toml", "[toolchain]\nchannel = \"nightly\"\n");
        Directory.Delete(Path.Combine(_game, "rust"), recursive: true);
        Run();
        Assert.Equal("[toolchain]\nchannel = \"nightly\"\n", Read("rust-toolchain.toml"));
    }

    /// <summary>
    /// A package's crate alone gives the game a library; built again, what says the same is not
    /// written again, and the game's lock, once cargo has had it, is kept while the engine's is what
    /// it was copied from; then the crate gone, the workspace goes.
    /// </summary>
    [Fact]
    public void APackagesRustAloneIsTheGamesAndGoesWithIt()
    {
        Package("acme.mini", "acme-mini");
        Assert.Equal("True", Run()["AbyssGameRust"], ignoreCase: true);
        Assert.Contains("members = [\"obj/abyss/rust\", \"packages/acme.mini/rust\"]", Read("Cargo.toml"), StringComparison.Ordinal);
        Assert.DoesNotContain("\ngame = ", Read("obj/abyss/rust/Cargo.toml"), StringComparison.Ordinal);

        // Built again with nothing changed, nothing is written again, so cargo sees nothing new.
        string root = Path.Combine(_game, "Cargo.toml");
        string library = Path.Combine(_game, "obj", "abyss", "rust", "Cargo.toml");
        DateTime written = new(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(root, written);
        File.SetLastWriteTimeUtc(library, written);
        File.AppendAllText(Path.Combine(_game, "Cargo.lock"), "\n# the game's own, as cargo resolved them\n");
        Run();
        Assert.EndsWith("# the game's own, as cargo resolved them\n", Read("Cargo.lock"), StringComparison.Ordinal);
        Assert.Equal((written, written), (File.GetLastWriteTimeUtc(root), File.GetLastWriteTimeUtc(library)));

        Directory.Delete(Path.Combine(_game, "packages", "acme.mini", "rust"), recursive: true);
        Assert.NotEqual("True", Run()["AbyssGameRust"], StringComparer.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(_game, "Cargo.toml")));
        Assert.False(File.Exists(Path.Combine(_game, "rust-toolchain.toml")));
    }

    /// <summary>A game with no Rust and none in its packages has no workspace, and no library of its own.</summary>
    [Fact]
    public void AGameWithNoRustHasNoWorkspace()
    {
        Write("packages/acme.plain/package.json", """{ "abyssPackage": 1, "id": "acme.plain", "version": "1.0.0" }""");

        Dictionary<string, string> said = Run();
        Assert.NotEqual("True", said["AbyssGameRust"], StringComparer.OrdinalIgnoreCase);
        Assert.Equal(string.Empty, said["AbyssGamePath"]);
        Assert.False(File.Exists(Path.Combine(_game, "Cargo.toml")));
        Assert.False(Directory.Exists(Path.Combine(_game, "obj", "abyss")));

        // Its executable's crate is still the build's, in obj, built with the engine's toolchain.
        Assert.False(File.Exists(Path.Combine(_game, "rust-toolchain.toml")));
        Assert.Equal(Toolchain(), Read("obj/rust-toolchain.toml"));
    }

    /// <summary>
    /// A Cargo.toml at the game's root that is not the build's is never written over: the build
    /// stops and says so. A crate whose manifest names no package stops it too.
    /// </summary>
    [Fact]
    public void AWorkspaceNotTheBuildsIsLeftAloneAndSaid()
    {
        Crate("rust", "rusty-game");
        Write("Cargo.toml", "[workspace]\nmembers = [\"rust\"]\n");

        (int exit, string output) = Ran();
        Assert.NotEqual(0, exit);
        Assert.Contains("is not the engine's: the build writes the workspace of a game's Rust there", output, StringComparison.Ordinal);
        Assert.Equal("[workspace]\nmembers = [\"rust\"]\n", Read("Cargo.toml"));

        File.Delete(Path.Combine(_game, "Cargo.toml"));
        Write("rust/Cargo.toml", "[dependencies]\nabyss-ffi = { workspace = true }\n");
        (exit, output) = Ran();
        Assert.NotEqual(0, exit);
        Assert.Contains("names no crate: its [package] has no name", output, StringComparison.Ordinal);
    }

    private void Crate(string folder, string name) =>
        Write(folder + "/Cargo.toml", $"[package]\nname = \"{name}\"\nversion = \"0.1.0\"\nedition.workspace = true\n\n[dependencies]\nabyss-ffi = {{ workspace = true }}\n");

    /// <summary>The toolchain the build names, the engine's channel read here apart from the build.</summary>
    private static string Toolchain()
    {
        string channel = System.Text.RegularExpressions.Regex.Match(
            File.ReadAllText(Path.Combine(Repository(), "rust", "rust-toolchain.toml")), "channel\\s*=\\s*\"([^\"]*)\"").Groups[1].Value;
        Assert.NotEmpty(channel);
        return $"# The Rust toolchain the game's Rust is built with, the engine's, named by the engine's build each time the game builds.\n[toolchain]\nchannel = \"{channel}\"\n";
    }

    private void Package(string id, string crate)
    {
        Write($"packages/{id}/package.json", $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "1.0.0" }""");
        Crate($"packages/{id}/rust", crate);
    }

    private void Write(string path, string text)
    {
        string full = Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string Read(string path) => File.ReadAllText(Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar))).Replace("\r\n", "\n");

    /// <summary>The workspace written, and what the game is then said to have.</summary>
    private Dictionary<string, string> Run()
    {
        (int exit, string output) = Ran("-getProperty:AbyssGameRust", "-getProperty:AbyssGameCrate", "-getProperty:AbyssGameLibrary", "-getProperty:AbyssGamePath");
        Assert.True(exit == 0, output);
        using JsonDocument said = JsonDocument.Parse(output);
        return said.RootElement.GetProperty("Properties").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString() ?? string.Empty);
    }

    /// <summary>The build's target that writes the workspace, alone, run on the game: what it exited with and said.</summary>
    private (int Exit, string Output) Ran(params string[] more)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host && File.Exists(host) ? host : "dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _game,
        };
        foreach (string argument in (string[])["msbuild", Path.Combine(_game, "Rusty Game.csproj"), "-t:AbyssRustWorkspace", "-nologo", "-nodeReuse:false", .. more])
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string variable in start.Environment.Keys.Where(key => key.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) || key.Equals("DOTNET_HOST_PATH", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(variable);
        }

        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + errors.Result);
    }

    /// <summary>Cargo run in <paramref name="folder"/>, with the toolchain named there: what it exited with and said.</summary>
    private static (int Exit, string Output) Cargo(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("cargo")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Remove("RUSTUP_TOOLCHAIN");
        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + errors.Result);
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

        throw new InvalidOperationException("the repository was not found above " + AppContext.BaseDirectory);
    }
}
