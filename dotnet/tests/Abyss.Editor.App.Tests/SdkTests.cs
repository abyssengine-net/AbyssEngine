using System.Diagnostics;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The engine's SDK: packed from the repository, and a game anywhere built with it - its package's
/// code too, as a project of the SDK's - by the editor's own build, the engine's library and native
/// library beside it; and a build into an executable, which needs Rust, saying how to get it where
/// cargo cannot be run.
/// </summary>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class SdkTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-sdk-" + Guid.NewGuid().ToString("N"));

    /// <summary>A version of the engine's SDK of this test's own, so what NuGet keeps of another is never read for it.</summary>
    private readonly string _version = "0.0.0-test." + Guid.NewGuid().ToString("N")[..12];

    /// <summary>The versions of the SDK a test packed, which NuGet then keeps.</summary>
    private readonly List<string> _kept = [];

    /// <summary>Where NuGet keeps the packages it was given, the SDK's among them, unpacked.</summary>
    private static string Packages => Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } named ? named : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

    /// <summary>The engine's native library as this machine's runtime names it.</summary>
    private static string NativeName => OperatingSystem.IsWindows() ? "abyss_ffi.dll" : OperatingSystem.IsMacOS() ? "libabyss_ffi.dylib" : "libabyss_ffi.so";

    public void Dispose()
    {
        string[] ids = ["abyssengine.sdk", .. Directory.Exists(Packages) ? Directory.GetDirectories(Packages, "abyssengine.sdk.native.*").Select(Path.GetFileName).OfType<string>() : []];
        foreach (string folder in (string[])[_root, .. ids.SelectMany(id => ((string[])[_version, .. _kept]).Select(version => Path.Combine(Packages, id, version)))])
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // A test that cannot tidy up is not a test that failed.
            }
        }
    }

    private string Write(string path, string text)
    {
        string full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    /// <summary>
    /// The SDK packed into a folder of the test's, at its own version, with the engine's libraries
    /// built for two other runtimes beside this one's, and a stale one for this runtime that the
    /// library just built is packed in place of: the SDK holding no library but the WebSockets a web
    /// build compiles in, and a package each of one, every package with its README, the engine's
    /// icon, its tags, the website and the repository for nuget.org's page; a game outside the repository naming it, with a package of its own, built by the
    /// editor's build, its package's project importing the SDK by name and version and nothing of
    /// the machine, the library of this runtime's package beside it, and put there again over a
    /// newer one; then built as for an executable with no cargo to run, refused before anything is
    /// built, saying where Rust is had; and built as where the library is published for no
    /// runtime, with no cargo to build one with, refused saying so.
    /// </summary>
    [Fact]
    public void AGameAnywhereIsBuiltWithTheEnginesSdk()
    {
        string own = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
        string[] others = [.. ((string[])["linux-x64", "osx-arm64", "win-arm64"]).Where(runtime => runtime != own).Take(2)];
        Write($"natives/{others[0]}/libabyss_ffi.so", "built elsewhere");
        Write($"natives/{others[1]}/libabyss_ffi.dylib", "built elsewhere too");
        Write($"natives/{others[1]}/notes.txt", "not a library");
        // Newer than what is packed from it, so a pack would not pass over it as already done.
        File.SetLastWriteTimeUtc(Write($"natives/{own}/{NativeName}", "stale"), DateTime.UtcNow.AddDays(1));

        string feed = Path.Combine(_root, "feed");
        Ran packed = DotNet(Path.Combine(Repository(), "dotnet"), "pack", Path.Combine(Repository(), "dotnet", "sdk", "AbyssEngine.Sdk.csproj"), "-c", "Debug", "-o", feed, $"-p:PackageVersion={_version}", $"-p:AbyssSdkNatives={Path.Combine(_root, "natives")}", "-nologo");
        Assert.True(packed.Exit == 0, packed.Output);

        Assert.Equal(
            ((string[])[$"AbyssEngine.Sdk.{_version}.nupkg", $"AbyssEngine.Sdk.Native.{others[0]}.{_version}.nupkg", $"AbyssEngine.Sdk.Native.{others[1]}.{_version}.nupkg", $"AbyssEngine.Sdk.Native.{own}.{_version}.nupkg"]).Order(StringComparer.Ordinal),
            Directory.GetFiles(feed).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(Entries($"AbyssEngine.Sdk.{_version}.nupkg"), name => name.Contains("abyss_ffi", StringComparison.Ordinal));
        Assert.Contains("dotnet/lib/web/System.Net.WebSockets.dll", Entries($"AbyssEngine.Sdk.{_version}.nupkg"));
        Assert.Contains("dotnet/lib/web/System.Net.WebSockets.Client.dll", Entries($"AbyssEngine.Sdk.{_version}.nupkg"));
        Assert.Equal([$"native/libabyss_ffi.so"], Entries($"AbyssEngine.Sdk.Native.{others[0]}.{_version}.nupkg").Where(name => name.StartsWith("native/", StringComparison.Ordinal)));
        Assert.Equal([$"native/libabyss_ffi.dylib"], Entries($"AbyssEngine.Sdk.Native.{others[1]}.{_version}.nupkg").Where(name => name.StartsWith("native/", StringComparison.Ordinal)));
        using (System.IO.Compression.ZipArchive package = System.IO.Compression.ZipFile.OpenRead(Path.Combine(feed, $"AbyssEngine.Sdk.Native.{own}.{_version}.nupkg")))
        {
            Assert.True(package.GetEntry($"native/{NativeName}")!.Length > "stale".Length);
        }

        foreach (string file in Directory.GetFiles(feed))
        {
            using System.IO.Compression.ZipArchive package = System.IO.Compression.ZipFile.OpenRead(file);
            Assert.True(package.GetEntry("README.md")?.Length > 0, file);
            Assert.True(package.GetEntry("abyss_128.png")?.Length > 0, file);
            using var spec = new StreamReader(package.Entries.Single(entry => entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).Open());
            string said = spec.ReadToEnd();
            Assert.Contains("<readme>README.md</readme>", said, StringComparison.Ordinal);
            Assert.Contains("<icon>abyss_128.png</icon>", said, StringComparison.Ordinal);
            Assert.Contains(Path.GetFileName(file).StartsWith("AbyssEngine.Sdk.Native.", StringComparison.Ordinal) ? "<tags>abyssengine native</tags>" : "game-engine", said, StringComparison.Ordinal);
            Assert.Contains("<projectUrl>https://abyssengine.net/</projectUrl>", said, StringComparison.Ordinal);
            Assert.Contains("url=\"https://github.com/abyssengine-net/AbyssEngine\"", said, StringComparison.Ordinal);
        }

        string[] Entries(string file)
        {
            using System.IO.Compression.ZipArchive package = System.IO.Compression.ZipFile.OpenRead(Path.Combine(feed, file));
            return [.. package.Entries.Select(entry => entry.FullName)];
        }

        Write("game/nuget.config", $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="abyss" value="{feed}" />
              </packageSources>
            </configuration>
            """);
        Write("game/Sdk Game.csproj", $"""
            <Project Sdk="AbyssEngine.Sdk/{_version}">
              <PropertyGroup>
                <RootNamespace>Sdk.Game</RootNamespace>
              </PropertyGroup>
            </Project>
            """);
        Write("game/scripts/Program.cs", """
            using System.Runtime.InteropServices;
            using Abyss.Core;

            namespace Sdk.Game;

            /// <summary>The game's own component.</summary>
            [AbyssComponent]
            [StructLayout(LayoutKind.Sequential)]
            public partial struct Health
            {
                /// <summary>How much.</summary>
                public float Value;
            }

            /// <summary>Starts it.</summary>
            public static class Program
            {
                /// <summary>What the game exits with.</summary>
                [STAThread]
                public static int Main(string[] args) => AbyssGame.Run(args) + (int)Acme.Mini.Tiny.Size;
            }
            """);
        Directory.CreateDirectory(Path.Combine(_root, "game", "assets"));
        Write("game/packages/acme.mini/package.json", """{ "abyssPackage": 1, "id": "acme.mini", "version": "1.0.0" }""");
        Write("game/packages/acme.mini/scripts/Tiny.cs", """
            using System.Runtime.InteropServices;
            using Abyss.Core;

            namespace Acme.Mini;

            /// <summary>The package's component.</summary>
            [AbyssComponent]
            [StructLayout(LayoutKind.Sequential)]
            public partial struct Tiny
            {
                /// <summary>How small.</summary>
                public float Width;

                /// <summary>A number.</summary>
                public static float Size => 0f;
            }
            """);

        string game = Path.Combine(_root, "game");
        GameBuild built = GameProject.Find(game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));
        string output = Path.GetDirectoryName(built.Assembly)!;
        foreach (string file in (string[])["Abyss.Core.dll", "Abyss.Native.dll", NativeName, "Acme.Mini.dll"])
        {
            Assert.True(File.Exists(Path.Combine(output, file)), file);
        }

        Assert.Equal(File.ReadAllBytes(Path.Combine(Packages, $"abyssengine.sdk.native.{own}", _version, "native", NativeName)), File.ReadAllBytes(Path.Combine(output, NativeName)));

        // One beside the game that is newer than the package's, as one built here or another version's is, is replaced.
        File.WriteAllText(Path.Combine(output, NativeName), "stale");
        File.SetLastWriteTimeUtc(Path.Combine(output, NativeName), DateTime.UtcNow.AddDays(1));
        Assert.True(GameProject.Find(game).Build().Built);
        Assert.Equal(File.ReadAllBytes(Path.Combine(Packages, $"abyssengine.sdk.native.{own}", _version, "native", NativeName)), File.ReadAllBytes(Path.Combine(output, NativeName)));

        string mini =File.ReadAllText(Path.Combine(game, "packages", "acme.mini", "Acme.Mini.csproj"));
        Assert.Contains($"<Import Project=\"Sdk.props\" Sdk=\"AbyssEngine.Sdk\" Version=\"{_version}\" />", mini, StringComparison.Ordinal);
        Assert.DoesNotContain(_root, mini, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Abyss.Package.targets", mini, StringComparison.Ordinal);

        Ran rustless = DotNet(game, "build", Path.Combine(game, "Sdk Game.csproj"), "-p:AbyssPlayer=true", "-p:AbyssCargo=no-cargo-here", "-nologo");
        Assert.NotEqual(0, rustless.Exit);
        Assert.Contains("Building Sdk Game into an executable needs Rust", rustless.Output, StringComparison.Ordinal);
        Assert.Contains("https://rustup.rs", rustless.Output, StringComparison.Ordinal);

        // As on a machine whose runtime the engine's library is not published for.
        Ran nativeless = DotNet(game, "build", Path.Combine(game, "Sdk Game.csproj"), "-p:AbyssSdkNativeRuntimes=none", "-p:AbyssCargo=no-cargo-here", "-nologo");
        Assert.NotEqual(0, nativeless.Exit);
        Assert.Contains($"The engine's library is not published for {own}, so Sdk Game builds it from the SDK's Rust, which needs Rust", nativeless.Output, StringComparison.Ordinal);
        Assert.Contains("https://rustup.rs", nativeless.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("its own or its packages'", nativeless.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game anywhere with its own Rust and a package with Rust, built with the SDK: the build writes
    /// their workspace at the game's root from the SDK's, naming the SDK's crates, and builds the game's
    /// library from both and the engine; the game's crate uses the package's as the workspace provides
    /// it, and each one's exports are in the library; built again as if the engine's library were
    /// published for no runtime, nothing of the engine's is built. Then a game without Rust: the engine's
    /// library is built from the SDK's Rust into the version's target folder, and that is the one beside
    /// the game.
    /// </summary>
    /// <remarks>
    /// It uses a fixed version, so its crates are always in the same place, and a fixed target folder of
    /// its own, so Bevy compiles there once and only the engine's crates rebuild from the SDK each run.
    /// Not the repository's target folder: every <c>abyss-ffi</c> build links <c>abyss_ffi.dll</c> there,
    /// the engine library the repository's tests load.
    /// </remarks>
    [Fact]
    public void AGameAnywhereHasRustOfItsOwnAndItsPackages()
    {
        const string version = "0.0.0-test.rust";
        _kept.Add(version);
        string feed = Path.Combine(_root, "feed");
        Ran packed = DotNet(Path.Combine(Repository(), "dotnet"), "pack", Path.Combine(Repository(), "dotnet", "sdk", "AbyssEngine.Sdk.csproj"), "-c", "Debug", "-o", feed, $"-p:PackageVersion={version}", "-nologo");
        Assert.True(packed.Exit == 0, packed.Output);

        string target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "cargo", "sdk-test") + Path.DirectorySeparatorChar;
        Write("game/nuget.config", $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="abyss" value="{feed}" />
              </packageSources>
            </configuration>
            """);
        Write("game/Directory.Build.props", $"""
            <Project>
              <PropertyGroup>
                <AbyssTargetRoot>{target}</AbyssTargetRoot>
              </PropertyGroup>
            </Project>
            """);
        Write("game/Rusty Game.csproj", $"""
            <Project Sdk="AbyssEngine.Sdk/{version}">
              <PropertyGroup>
                <RootNamespace>Rusty.Game</RootNamespace>
              </PropertyGroup>
            </Project>
            """);
        Write("game/scripts/Program.cs", """
            namespace Rusty.Game;

            /// <summary>Starts it.</summary>
            public static class Program
            {
                /// <summary>What the game exits with.</summary>
                [STAThread]
                public static int Main(string[] args) => AbyssGame.Run(args);
            }
            """);
        Directory.CreateDirectory(Path.Combine(_root, "game", "assets"));
        Write("game/rust/Cargo.toml", """
            [package]
            name = "rusty-game"
            version = "0.1.0"
            edition.workspace = true
            publish = false

            [dependencies]
            abyss-ffi = { workspace = true }
            acme-mini = { workspace = true }
            """);
        Write("game/rust/src/lib.rs", """
            //! The game's Rust, naming the package's.

            /// Asked for by the test, of the game's library.
            #[unsafe(no_mangle)]
            pub extern "C" fn rusty_game_answer() -> u32 {
                acme_mini::half() * 2
            }
            """);
        Write("game/packages/acme.mini/package.json", """{ "abyssPackage": 1, "id": "acme.mini", "version": "1.0.0" }""");
        Write("game/packages/acme.mini/rust/Cargo.toml", """
            [package]
            name = "acme-mini"
            version = "1.0.0"
            edition.workspace = true
            license = "MIT"

            [dependencies]
            abyss-ffi = { workspace = true }
            bevy_app = { workspace = true }
            """);
        Write("game/packages/acme.mini/rust/src/lib.rs", """
            //! The package's Rust: a plugin, and what the game's crate asks of it.

            use bevy_app::{App, Plugin};

            /// Half the answer.
            pub fn half() -> u32 {
                21
            }

            /// The package's plugin.
            pub struct MiniPlugin;

            impl Plugin for MiniPlugin {
                fn build(&self, _app: &mut App) {}
            }

            abyss_ffi::plugin!(MiniPlugin);

            /// Asked for by the test, of the game's library.
            #[unsafe(no_mangle)]
            pub extern "C" fn acme_mini_answer() -> u32 {
                half()
            }
            """);

        string game = Path.Combine(_root, "game");
        GameBuild built = GameProject.Find(game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));
        Assert.Equal(OperatingSystem.IsWindows() ? "abyss_game_game" : "libabyss_game_game", Path.GetFileNameWithoutExtension(built.Library));

        string workspace = File.ReadAllText(Path.Combine(game, "Cargo.toml"));
        Assert.StartsWith("# The workspace of the game's Rust, written by the engine's build", workspace, StringComparison.Ordinal);
        Assert.Contains("members = [\"obj/abyss/rust\", \"rust\", \"packages/acme.mini/rust\"]", workspace, StringComparison.Ordinal);
        Assert.Contains("acme-mini = { path = \"packages/acme.mini/rust\" }", workspace, StringComparison.Ordinal);
        Assert.Contains($"abyssengine.sdk/{version}/rust/crates/abyss-ffi\"", workspace, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Repository().Replace('\\', '/'), workspace, StringComparison.OrdinalIgnoreCase);

        // The copy beside the game, which nothing else of this run loads, and the engine in it not started.
        string library = Path.Combine(Path.GetDirectoryName(built.Assembly)!, Path.GetFileName(built.Library!));
        nint loaded = System.Runtime.InteropServices.NativeLibrary.Load(library);
        try
        {
            unsafe
            {
                Assert.Equal(42u, ((delegate* unmanaged<uint>)System.Runtime.InteropServices.NativeLibrary.GetExport(loaded, "rusty_game_answer"))());
                Assert.Equal(21u, ((delegate* unmanaged<uint>)System.Runtime.InteropServices.NativeLibrary.GetExport(loaded, "acme_mini_answer"))());
            }

            Assert.True(System.Runtime.InteropServices.NativeLibrary.TryGetExport(loaded, "abyss_abi_version", out _));
        }
        finally
        {
            System.Runtime.InteropServices.NativeLibrary.Free(loaded);
        }

        // A game's own library takes the engine's place, so with none published for this runtime nothing of the engine's is built.
        Ran again = DotNet(game, "build", Path.Combine(game, "Rusty Game.csproj"), "-c", GameProject.Configuration, "-p:AbyssSdkNativeRuntimes=none", "-v:n", "-nologo");
        Assert.True(again.Exit == 0, again.Output);
        Assert.DoesNotContain("built from the SDK's Rust", again.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("build -p abyss-ffi", again.Output, StringComparison.Ordinal);

        // Built afresh, not found from a run before.
        string engine = Path.Combine(target, GameProject.Configuration.ToLowerInvariant(), NativeName);
        File.Delete(engine);
        File.Copy(Path.Combine(game, "nuget.config"), Write("plain/nuget.config", ""), overwrite: true);
        Write("plain/Directory.Build.props", $"""
            <Project>
              <PropertyGroup>
                <AbyssTargetRoot>{target}</AbyssTargetRoot>
                <AbyssSdkNativeRuntimes>none</AbyssSdkNativeRuntimes>
              </PropertyGroup>
            </Project>
            """);
        Write("plain/Plain Game.csproj", $"""
            <Project Sdk="AbyssEngine.Sdk/{version}">
              <PropertyGroup>
                <RootNamespace>Plain.Game</RootNamespace>
              </PropertyGroup>
            </Project>
            """);
        Write("plain/scripts/Program.cs", """
            namespace Plain.Game;

            /// <summary>Starts it.</summary>
            public static class Program
            {
                /// <summary>What the game exits with.</summary>
                [STAThread]
                public static int Main(string[] args) => AbyssGame.Run(args);
            }
            """);
        Directory.CreateDirectory(Path.Combine(_root, "plain", "assets"));

        GameBuild plain = GameProject.Find(Path.Combine(_root, "plain")).Build();
        Assert.True(plain.Built, string.Join("\n", plain.Errors));
        string beside = Path.Combine(Path.GetDirectoryName(plain.Assembly)!, NativeName);
        Assert.Equal(File.ReadAllBytes(engine), File.ReadAllBytes(beside));

        File.WriteAllText(beside, "stale");
        File.SetLastWriteTimeUtc(beside, DateTime.UtcNow.AddDays(1));
        Assert.True(GameProject.Find(Path.Combine(_root, "plain")).Build().Built);
        Assert.Equal(File.ReadAllBytes(engine), File.ReadAllBytes(beside));
    }

    /// <summary>What running the .NET SDK said, and what it exited with.</summary>
    private sealed record Ran(int Exit, string Output);

    /// <summary>Runs the .NET SDK as the editor's build does: none of the test run's own MSBuild variables, which would point it at this build's tools.</summary>
    private static Ran DotNet(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host && File.Exists(host) ? host : "dotnet")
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

        foreach (string variable in start.Environment.Keys.Where(key => key.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) || key.Equals("DOTNET_HOST_PATH", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(variable);
        }

        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return new Ran(process.ExitCode, output + errors.Result);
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
