using System.Diagnostics;
using System.Text.Json;
using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// What a game's executable is built with, as its project says before anything is built: compiled
/// for speed, or for size where its Player says or the command line does, each in a folder of its
/// own; and nothing of where it was built kept in it.
/// </summary>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class PlayerBuildTests : IDisposable
{
    /// <summary>A NuGet package of native libraries alone, made by a test in a feed of the game's own.</summary>
    private const string NativeAssets = "Abyss.Tests.NativeAssets";

    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-player-build-" + Guid.NewGuid().ToString("N"));

    public PlayerBuildTests()
    {
        string engine = Path.Combine(Repository(), "dotnet");
        Directory.CreateDirectory(_game);
        File.WriteAllText(
            Path.Combine(_game, "Built Game.csproj"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <RootNamespace>Built.Game</RootNamespace>
              </PropertyGroup>
              <Import Project="{Path.Combine(engine, "build", "Abyss.Game.targets")}" />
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
    /// Speed unless the game's Player says Size, and what the command line says over either: opt-level
    /// 3 or "s", each built in a target folder of its own; and the paths that would name the machine -
    /// cargo's registry, the engine's Rust, the game - each given a short name, the debug file its name
    /// alone.
    /// </summary>
    [Fact]
    public void AGamesExecutableIsBuiltForWhatItsPlayerSays()
    {
        Dictionary<string, string> speed = Player();
        Assert.Equal(("speed", "3"), (speed["AbyssPlayerOptimize"], speed["AbyssPlayerOptLevel"]));
        Assert.EndsWith(Path.DirectorySeparatorChar + "player" + Path.DirectorySeparatorChar, speed["AbyssPlayerTargetDir"], StringComparison.Ordinal);

        new PlayerSettings { Optimize = BuildOptimization.Size }.Write(_game);
        Dictionary<string, string> size = Player();
        Assert.Equal(("size", "\"s\""), (size["AbyssPlayerOptimize"], size["AbyssPlayerOptLevel"]));
        Assert.EndsWith(Path.DirectorySeparatorChar + "player-size" + Path.DirectorySeparatorChar, size["AbyssPlayerTargetDir"], StringComparison.Ordinal);
        Assert.Equal("speed", Player("-p:AbyssPlayerOptimize=speed")["AbyssPlayerOptimize"]);

        string flags = size["AbyssPlayerRustFlags"];
        Assert.Contains($"'--remap-path-prefix={size["AbyssCargoHome"]}{Path.DirectorySeparatorChar}registry{Path.DirectorySeparatorChar}src=crates'", flags, StringComparison.Ordinal);
        Assert.Contains($"'--remap-path-prefix={size["AbyssRustRoot"].TrimEnd('\\', '/')}=abyss'", flags, StringComparison.Ordinal);
        Assert.Contains($"'--remap-path-prefix={_game}=game'", flags, StringComparison.Ordinal);
        // The linker's note of a debug file, by its name alone: Windows' linker alone takes it.
        Assert.Equal(OperatingSystem.IsWindows(), flags.Contains("'link-arg=/PDBALTPATH:%_PDB%'", StringComparison.Ordinal));
    }

    /// <summary>
    /// For arm64 no static is preinitialized, as .NET's arm64 JIT gets a preinitialized array's
    /// address wrong, unless the command line says otherwise; for x64 they are, as ever.
    /// </summary>
    [Fact]
    public void AnArm64ExecutablePreinitializesNoStatic()
    {
        Assert.Equal(string.Empty, Player("-p:RuntimeIdentifier=win-x64")["AbyssPlayerPreinitialize"]);
        Assert.Equal("false", Player("-p:RuntimeIdentifier=osx-arm64")["AbyssPlayerPreinitialize"]);
        Assert.Equal("false", Player("-p:RuntimeIdentifier=linux-arm64")["AbyssPlayerPreinitialize"]);
        Assert.Equal("true", Player("-p:RuntimeIdentifier=osx-arm64", "-p:AbyssPlayerPreinitialize=true")["AbyssPlayerPreinitialize"]);
    }

    /// <summary>
    /// An executable is built with .NET's invariant globalization, so a Linux machine with no ICU starts
    /// it, unless the game's Player gives it culture data, or the command line says.
    /// </summary>
    [Fact]
    public void AGamesExecutableCarriesCultureDataOnlyWhereItsPlayerSays()
    {
        Assert.Equal("true", Player()["InvariantGlobalization"]);

        new PlayerSettings { CultureData = true }.Write(_game);
        Dictionary<string, string> culture = Player();
        Assert.Equal(("true", string.Empty), (culture["AbyssPlayerCultureData"], culture["InvariantGlobalization"]));
        Assert.Equal("true", Player("-p:InvariantGlobalization=true")["InvariantGlobalization"]);
    }

    /// <summary>
    /// A game's Rust, built as the library the editor and <c>dotnet run</c> load in place of the
    /// engine's, is built with the engine's editor feature, which its executable is built without;
    /// and the library is named after the game's folder, as every game's is built in one place.
    /// </summary>
    [Fact]
    public void AGamesRustIsBuiltForTheEditorWithWhatOnlyTheEditorDoes()
    {
        Dictionary<string, string> library = Evaluated(["AbyssGameCargoFeatures", "AbyssGameLibrary", "AbyssGameFile"]);
        Assert.Equal("--features abyss-ffi/editor", library["AbyssGameCargoFeatures"]);
        string folder = Path.GetFileName(_game).Replace('-', '_');
        Assert.Equal("abyss_game_" + folder, library["AbyssGameLibrary"]);
        Assert.Contains("abyss_game_" + folder, library["AbyssGameFile"], StringComparison.Ordinal);
    }

    /// <summary>The player's properties as the game's project gives them, built for an executable, nothing built.</summary>
    /// <summary>
    /// A game's executable is built with the engine's modules its packs need, which the editor finds,
    /// and those its compiled C# names: an entry point only such a game calls, or a component's name it
    /// writes as a string. Every module where nothing is known, and those the command line names over
    /// both; the Profiler only where its build profile asks for it. Each its own feature, however many
    /// the build finds.
    /// </summary>
    [Fact]
    public void AGamesExecutableHasTheEngineModulesItsPacksAndItsCodeUse()
    {
        // What NativeAOT makes of a game's C#, as far as the build reads it: an entry point named, and a
        // string written, its length first and a zero after.
        string library = Path.Combine(_game, "game.lib");
        using (var bytes = new MemoryStream())
        {
            bytes.Write("\0abyss_audio_play\0"u8);
            bytes.Write(BitConverter.GetBytes("PointLight".Length));
            bytes.Write(System.Text.Encoding.Unicode.GetBytes("PointLight\0"));
            File.WriteAllBytes(library, bytes.ToArray());
        }

        // Two asked for, so MSBuild says them as JSON, as it says one bare.
        string Features(params string[] more) =>
            Evaluated(["AbyssEngineModulesToml", "AbyssEngineModulesAll"], ["-t:AbyssEngineModules", "-p:AbyssPlayer=true", $"-p:NativeBinary={library}", .. more])["AbyssEngineModulesToml"];

        Assert.Equal("\"audio\", \"gamepads\", \"3d\"", Features("-p:AbyssEngineModulesFound=gamepads"));
        Assert.Equal("\"audio\", \"gamepads\", \"ui\", \"3d\"", Features("-p:AbyssEngineModulesFound=gamepads%3Bui"));
        Assert.Equal("\"audio\", \"3d\"", Features("-p:AbyssEngineModulesFound=none"));
        Assert.Equal("\"audio\", \"gamepads\", \"ui\", \"3d\", \"clouds\", \"video\"", Features());
        Assert.Equal("\"ui\"", Features("-p:AbyssEngineModules=ui"));

        // The Profiler is in a build whose profile asks for it, and in no other, whatever names it.
        Assert.Equal("\"audio\", \"gamepads\", \"3d\", \"profiler\"", Features("-p:AbyssEngineModulesFound=gamepads", "-p:AbyssProfiler=true"));
        Assert.Equal("\"ui\", \"profiler\"", Features("-p:AbyssEngineModules=ui", "-p:AbyssProfiler=true"));
        Assert.Equal(string.Empty, Features("-p:AbyssEngineModules=profiler"));

        // A word inside a longer string is not the component's name.
        File.WriteAllBytes(library, [.. BitConverter.GetBytes("PointLights".Length), .. System.Text.Encoding.Unicode.GetBytes("PointLights\0")]);
        Assert.Equal("\"gamepads\"", Features("-p:AbyssEngineModulesFound=gamepads"));

        // A video's sound plays through the engine's audio, so code that plays one has both.
        File.WriteAllBytes(library, "\0abyss_video_play\0"u8.ToArray());
        Assert.Equal("\"audio\", \"gamepads\", \"video\"", Features("-p:AbyssEngineModulesFound=gamepads"));

        // Clouds are drawn by a 3D camera, so code that gives a camera clouds has both.
        File.WriteAllBytes(library, "\0abyss_camera_set_clouds\0"u8.ToArray());
        Assert.Equal("\"gamepads\", \"3d\", \"clouds\"", Features("-p:AbyssEngineModulesFound=gamepads"));
    }

    private Dictionary<string, string> Player(params string[] more) =>
        Evaluated(["AbyssPlayerOptimize", "AbyssPlayerOptLevel", "AbyssPlayerTargetDir", "AbyssPlayerRustFlags", "AbyssCargoHome", "AbyssRustRoot", "AbyssPlayerCultureData", "InvariantGlobalization", "AbyssPlayerPreinitialize"], ["-p:AbyssPlayer=true", .. more]);

    /// <summary>The properties <paramref name="names"/> as the game's project gives them, nothing built.</summary>
    /// <summary>
    /// A package's native libraries are those of the runtime the game is built for: the machine's own
    /// for the editor and dotnet run, the player's for its executable, which its build copies beside
    /// it; each a library, with its version after a shared object's, not a license beside them, and
    /// not another runtime's.
    /// </summary>
    [Fact]
    public void APackagesNativeLibrariesAreThoseOfTheRuntimeBuiltFor()
    {
        string own = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
        foreach (string file in (string[])[$"native/{own}/own.dll", $"native/{own}/libown.so", $"native/{own}/libown.dylib", $"native/{own}/LICENSE.txt",
            "native/linux-arm64/librock.so", "native/linux-arm64/librock.so.3", "native/linux-arm64/notes.md", "native/win-arm64/rock.dll"])
        {
            string path = Path.Combine(_game, "packages", "acme.rock", file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file);
        }

        Assert.Equal([$"packages/acme.rock/native/{own}/libown.dylib", $"packages/acme.rock/native/{own}/libown.so", $"packages/acme.rock/native/{own}/own.dll"], Libraries());
        Assert.Equal(["packages/acme.rock/native/linux-arm64/librock.so", "packages/acme.rock/native/linux-arm64/librock.so.3"], Libraries("-p:AbyssPlayer=true", "-p:RuntimeIdentifier=linux-arm64"));

        // Found as the build runs, after the packages settings/packages.json lists are put back, not as the project is read.
        string[] Libraries(params string[] more) => [.. EvaluatedItems("AbyssPackageNative", ["-t:AbyssPackageNatives", .. more]).Select(item => item.Replace('\\', '/')).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// A NuGet package's native libraries go beside the executable too: those NuGet resolves for the
    /// runtime built for, each a library, with its version after a shared object's; not a license or a
    /// debugger's file beside them, and not another runtime's.
    /// </summary>
    [Fact]
    public void ANuGetPackagesNativeLibrariesAreThoseOfTheRuntimeBuiltFor()
    {
        string own = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
        string feed = Path.Combine(_game, "feed");
        Directory.CreateDirectory(feed);
        using (var archive = System.IO.Compression.ZipFile.Open(Path.Combine(feed, $"{NativeAssets}.1.0.0.nupkg"), System.IO.Compression.ZipArchiveMode.Create))
        {
            Write(archive, $"{NativeAssets}.nuspec", $"""
                <?xml version="1.0" encoding="utf-8"?>
                <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
                  <metadata><id>{NativeAssets}</id><version>1.0.0</version><authors>Abyss</authors><description>Native libraries and nothing else.</description></metadata>
                </package>
                """);
            foreach (string file in (string[])[$"{own}/native/rock.dll", $"{own}/native/librock.so", $"{own}/native/librock.so.3", $"{own}/native/librock.so.3.1", $"{own}/native/librock.dylib",
                $"{own}/native/LICENSE.txt", $"{own}/native/rock.pdb", "linux-arm64/native/libpebble.so", "win-arm64/native/pebble.dll"])
            {
                Write(archive, "runtimes/" + file, file);
            }
        }

        File.WriteAllText(Path.Combine(_game, "nuget.config"), """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration><packageSources><add key="here" value="feed" /></packageSources></configuration>
            """);
        string project = Path.Combine(_game, "Built Game.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", $"""
              <ItemGroup><PackageReference Include="{NativeAssets}" Version="1.0.0" /></ItemGroup>
            </Project>
            """, StringComparison.Ordinal));

        // The package as this test makes it, not as a run before left it in NuGet's folder, and none left there after.
        string extracted = Path.Combine(
            Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } packages ? packages : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages"),
            NativeAssets.ToLowerInvariant());
        Forget();
        try
        {
            Assert.Equal(["librock.dylib", "librock.so", "librock.so.3", "librock.so.3.1", "rock.dll"], Libraries($"-p:RuntimeIdentifier={own}"));
            Assert.Equal(["libpebble.so"], Libraries("-p:RuntimeIdentifier=linux-arm64"));
        }
        finally
        {
            Forget();
        }

        string[] Libraries(string runtime) =>
            [.. EvaluatedItems("AbyssNuGetNative", "-restore", "-t:AbyssNuGetNatives", "-p:AbyssPlayer=true", runtime).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];

        void Forget()
        {
            if (Directory.Exists(extracted))
            {
                Directory.Delete(extracted, recursive: true);
            }
        }

        static void Write(System.IO.Compression.ZipArchive archive, string name, string text)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(text);
        }
    }

    /// <summary>
    /// A package settings/packages.json lists that the game's packages folder is missing is put back
    /// as the build starts, from the registry AbyssRegistry names, so that very build finds its native
    /// libraries; what was put back is in the report the editor reads into its Logs.
    /// </summary>
    [Fact]
    public void AListedPackageMissingIsPutBackAsTheBuildStarts()
    {
        string own = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
        string made = Path.Combine(_game, "obj", "made-rock");
        string registry = Path.Combine(_game, "obj", "registry");
        Directory.CreateDirectory(Path.Combine(made, "native", own));
        File.WriteAllText(Path.Combine(made, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "acme.rock", "version": "0.0.1" }""");
        File.WriteAllText(Path.Combine(made, "native", own, "own.dll"), "own");
        new PackageRegistry(registry).Export(made, "1.0.0");
        PackageList.Write(_game, [new ListedPackage("acme.rock", "1.0.0", PackageSource.Assets)]);

        Assert.Equal(
            [$"packages/acme.rock/native/{own}/own.dll"],
            [.. EvaluatedItems("AbyssPackageNative", "-t:AbyssPackageNatives", $"-p:AbyssRegistry={registry}").Select(item => item.Replace('\\', '/'))]);
        Assert.Equal(
            ["put back acme.rock 1.0.0 from the registry, as settings/packages.json lists it"],
            File.ReadAllLines(Path.Combine(_game, "obj", "packages-restored.txt")));
    }

    /// <summary>
    /// The page a web build writes: its scripts pointed at the page's own for the calls of WASI; each
    /// package's web folder in packages/&lt;id&gt;, so two packages' Ads.js never meet, and one gone
    /// since the last build gone from it; the game's web folder over all of it, a file of the same
    /// name as one the build wrote taking its place and said to, but its own page, left out with a
    /// warning where Player picks another; every script at the top of one named for the page to load
    /// before the game starts, but one standing in for the build's own; the size of its module and its
    /// pack, which the page counts how far along it is by, as a server may say another or none; the
    /// template Player picks, filled with the game's title, colors, icon and badge, or the game's own;
    /// and game.js and game.d.ts taken from between the marks of the generator's AbyssGameScript.g.cs,
    /// none where the game has no such file. Every template the engine ships is left with nothing of
    /// its own to fill.
    /// </summary>
    [Fact]
    public void TheWebPageIsWrittenWithTheGamesScriptsAndItsPackagesAndTheHalfOfItsExportedMethods()
    {
        string engine = Path.Combine(Repository(), "dotnet");
        string templates = Path.Combine(engine, "build", "player-web", "templates");
        string output = Path.Combine(_game, "out") + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(output);
        File.WriteAllText(
            Path.Combine(output, "game-webgpu.js"),
            "import * as import1 from \"wasi_snapshot_preview1\";\nimport * as import2 from \"wasi:http/types@0.2.0\";\nimport * as import3 from \"wasi:clocks/monotonic-clock@0.2.0\";\nimport * as import4 from \"abyss:web/web-socket\";\n");
        File.WriteAllText(Path.Combine(output, "game-webgpu_bg.wasm"), "wasm!");
        File.WriteAllText(Path.Combine(output, "game.abypack"), "abp");
        string generated = Path.Combine(_game, "AbyssGameScript.g.cs");
        File.WriteAllText(generated, "// <auto-generated/>\n/*abyss:game.js\nexport const Game = {};\nabyss:game.js*/\n/*abyss:game.d.ts\nexport declare const Game: {};\nabyss:game.d.ts*/\n");
        Write("web/Ads.js", "export function showRewarded() {}");
        Write("web/art/banner.png", "png");
        Write("web/index.html", "<!doctype html><title>@ABYSS_TITLE@</title>");
        Write("web/favicon.ico", "ico");
        Write("web/icon.png", "mine");
        Write("out/packages/acme.gone/Gone.js", "export function gone() {}");
        Write("packages/acme.ads/web/Ads.js", "export function show() {}");
        Write("packages/acme.plain/scripts/Plain.cs", "class Plain;");
        Write("logo.png", "png");
        File.WriteAllText(
            Path.Combine(_game, "page.proj"),
            $"""
            <Project>
              <Import Project="{Path.Combine(engine, "build", "Abyss.Web.targets")}" />
              <Target Name="Page">
                <AbyssWriteWebPage Template="{Path.Combine(engine, "build", "player-web", "page")}" Page="$(Page)" Output="{output}" Graphics="webgpu" Title="Dress &amp; Up" Packs="game.abypack"
                                   Web="{Path.Combine(_game, "web")}" Packages="{Path.Combine(_game, "packages")}" Background="#F4EFE6" Accent="#e0517a" Badge="$(Badge)" Icon="{Path.Combine(_game, "logo.png")}" GameScript="$(Script)" />
              </Target>
            </Project>
            """);

        string said = Page(Path.Combine(templates, "branded", "index.html"), badge: true, generated);
        string runtime = File.ReadAllText(Path.Combine(output, "abyss-web.js"));
        Assert.Contains("const built = { \"title\": \"Dress & Up\", \"packs\": [\"game.abypack\"], \"graphics\": [\"webgpu\"], \"scripts\": [\"Ads\", \"acme.ads/Ads\"], \"sizes\": {\"game-webgpu_bg.wasm\": 5, \"game.abypack\": 3} };", runtime, StringComparison.Ordinal);
        Assert.Contains("export async function callGame(", runtime, StringComparison.Ordinal);
        Assert.Equal("export function showRewarded() {}", File.ReadAllText(Path.Combine(output, "Ads.js")));
        Assert.Equal("ico", File.ReadAllText(Path.Combine(output, "favicon.ico")));
        Assert.True(File.Exists(Path.Combine(output, "art", "banner.png")));
        Assert.Equal("export function show() {}", File.ReadAllText(Path.Combine(output, "packages", "acme.ads", "Ads.js")));
        Assert.Equal(["acme.ads"], Directory.GetDirectories(Path.Combine(output, "packages")).Select(Path.GetFileName));
        Assert.False(Directory.Exists(Path.Combine(output, "web")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(output, "icon.png")));
        Assert.Contains("abyss: web/icon.png takes the place of the build's own", said, StringComparison.Ordinal);
        Assert.DoesNotContain("web/favicon.ico takes the place", said, StringComparison.Ordinal);
        Assert.Contains("Dress & Up's web/index.html is left out, as Player picks another page", said, StringComparison.Ordinal);
        Assert.Equal("export const Game = {};\n", File.ReadAllText(Path.Combine(output, "game.js")));
        Assert.Equal("export declare const Game: {};\n", File.ReadAllText(Path.Combine(output, "game.d.ts")));
        Assert.Equal(
            "import * as import1 from \"./abyss-web.js\";\nimport { wasiHttpTypes as import2 } from \"./abyss-web.js\";\nimport { wasiClocksMonotonicClock as import3 } from \"./abyss-web.js\";\nimport { abyssWebWebSocket as import4 } from \"./abyss-web.js\";\n",
            File.ReadAllText(Path.Combine(output, "game-webgpu.js")));

        string page = File.ReadAllText(Path.Combine(output, "index.html"));
        Assert.Contains("<title>Dress &amp; Up</title>", page, StringComparison.Ordinal);
        Assert.Contains("--background: #f4efe6; --accent: #e0517a; --ink: #1d1a24;", page, StringComparison.Ordinal);
        Assert.Contains("<img class=\"icon\" src=\"icon.png\" alt=\"\">", page, StringComparison.Ordinal);
        Assert.Contains("<link rel=\"icon\" href=\"icon.png\">", page, StringComparison.Ordinal);
        Assert.Contains("<div class=\"badge\" >Made with", page, StringComparison.Ordinal);

        // Each of the engine's templates, filled, the badge off: a canvas Bevy draws on, the game
        // played, nothing of the template's own left.
        foreach (string template in Directory.GetDirectories(templates))
        {
            Page(Path.Combine(template, "index.html"), badge: false, generated);
            page = File.ReadAllText(Path.Combine(output, "index.html"));
            Assert.DoesNotContain("@ABYSS_", page, StringComparison.Ordinal);
            Assert.Contains("<canvas id=\"abyss\"", page, StringComparison.Ordinal);
            Assert.Contains("import { play } from \"./abyss-web.js\";", page, StringComparison.Ordinal);
            Assert.DoesNotContain("Made with", page.Replace(" hidden>Made with", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        }

        // The game's own page, Player's pick, filled as the engine's are, and nothing left out.
        said = Page(Path.Combine(_game, "web", "index.html"), badge: true, generated);
        Assert.Equal("<!doctype html><title>Dress &amp; Up</title>", File.ReadAllText(Path.Combine(output, "index.html")));
        Assert.DoesNotContain("is left out", said, StringComparison.Ordinal);

        // A script of the name of one the build writes takes its place, and is not loaded as the game's.
        Write("web/game.js", "export const Game = { mine: true };");
        said = Page(Path.Combine(templates, "branded", "index.html"), badge: true, generated);
        Assert.Equal("export const Game = { mine: true };", File.ReadAllText(Path.Combine(output, "game.js")));
        Assert.Contains("abyss: web/game.js takes the place of the build's own", said, StringComparison.Ordinal);
        Assert.Contains("\"scripts\": [\"Ads\", \"acme.ads/Ads\"]", File.ReadAllText(Path.Combine(output, "abyss-web.js")), StringComparison.Ordinal);
        File.Delete(Path.Combine(_game, "web", "game.js"));

        // A game with no [JSImport] or [JSExport] method has no generated half, and no game.js.
        File.Delete(Path.Combine(output, "game.js"));
        File.WriteAllText(Path.Combine(output, "game-webgpu.js"), "import * as import1 from \"wasi_snapshot_preview1\";\n");
        Page(Path.Combine(templates, "minimal", "index.html"), badge: true, Path.Combine(_game, "none.g.cs"));
        Assert.False(File.Exists(Path.Combine(output, "game.js")));

        string Page(string template, bool badge, string script)
        {
            (int exit, string log, string errors) = MsBuild([Path.Combine(_game, "page.proj"), "-nologo", "-t:Page", $"-p:Page={template}", $"-p:Badge={badge}", $"-p:Script={script}"]);
            Assert.True(exit == 0, log + errors);
            return log;
        }

        void Write(string file, string text)
        {
            string path = Path.Combine(_game, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }

    /// <summary>
    /// Built for the web, a game calls each of its packages' libraries built for it straight, as
    /// lib&lt;name&gt;.a's &lt;name&gt;, with .NET's compression, which is all a game with none calls so;
    /// and a package with native libraries but none for the web stops the build, by its name, as a
    /// browser could not make its calls.
    /// </summary>
    [Fact]
    public void APackagesLibrariesForTheWebAreCalledStraightAndOneWithoutThemStopsTheBuild()
    {
        string[] web = ["-t:AbyssWebNatives", "-p:AbyssPlayer=true", "-p:AbyssPlayerWeb=true"];
        Assert.Equal(["abyss_ffi", "libSystem.IO.Compression.Native"], Called());

        Add("acme.rock", "native/win-x64/rock.dll", "native/wasi-wasm/librock.a", "native/LICENSE.txt");
        Add("acme.paper", "scripts/Paper.cs");
        Assert.Equal(["abyss_ffi", "libSystem.IO.Compression.Native", "rock"], Called());

        Add("acme.stone", "native/linux-x64/libstone.so");
        (int exit, string output, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. web]);
        Assert.NotEqual(0, exit);
        Assert.Contains("cannot be built for the web, as a browser could not make the native calls of its packages with no native library built for the web (native/wasi-wasm): acme.stone.", output, StringComparison.Ordinal);

        string[] Called() => [.. EvaluatedItems("DirectPInvoke", web).Order(StringComparer.Ordinal)];

        void Add(string package, params string[] files)
        {
            foreach (string file in files)
            {
                string path = Path.Combine(_game, "packages", package, file.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file);
            }
        }
    }

    /// <summary>
    /// Built for Android, a game calls each of its packages' libraries built for it straight, as
    /// lib&lt;name&gt;.a's &lt;name&gt;, which its build links into its libmain.so; and a package with
    /// native libraries but none for Android stops the build, by its name, as a phone could not make
    /// its calls. Built for x86-64 as well, the second publish links the libraries built for that, and
    /// the app lists both processors. Its C# is compiled for .NET's Android.
    /// </summary>
    [Fact]
    public void APackagesLibrariesForAndroidAreCalledStraightAndOneWithoutThemStopsTheBuild()
    {
        string[] android = ["-t:AbyssAndroidNatives", "-p:AbyssPlayer=true", "-p:AbyssPlayerAndroid=true"];
        string[] before = Called();
        Assert.DoesNotContain("rock", before);

        Add("acme.rock", "native/win-x64/rock.dll", "native/android-arm64/librock.a", "native/wasi-wasm/librock.a", "native/LICENSE.txt");
        Add("acme.paper", "scripts/Paper.cs");
        Assert.Equal([.. before.Append("rock").Order(StringComparer.Ordinal)], Called());
        Assert.Equal(
            ["packages/acme.rock/native/android-arm64/librock.a"],
            [.. EvaluatedItems("AbyssAndroidNative", android).Select(item => Path.GetRelativePath(_game, item).Replace('\\', '/'))]);

        string[] second = [.. android, "-p:AbyssAndroidX64=true", "-p:RuntimeIdentifier=android-x64", "-p:_AbyssAndroidSecond=true"];
        Add("acme.rock", "native/android-x64/librock.a");
        Assert.Equal(
            ["packages/acme.rock/native/android-x64/librock.a"],
            [.. EvaluatedItems("AbyssAndroidNative", second).Select(item => Path.GetRelativePath(_game, item).Replace('\\', '/'))]);
        Dictionary<string, string> first = Evaluated(["_AbyssAndroidRust", "_AbyssAndroidAbi", "_AbyssAndroidAbis", "RuntimeIdentifiers"], [.. android, "-p:AbyssAndroidX64=true"]);
        Assert.Equal(("aarch64-linux-android", "arm64-v8a", "\"arm64-v8a\", \"x86_64\"", "android-arm64;android-x64"), (first["_AbyssAndroidRust"], first["_AbyssAndroidAbi"], first["_AbyssAndroidAbis"], first["RuntimeIdentifiers"]));
        Dictionary<string, string> x64 = Evaluated(["_AbyssAndroidRust", "_AbyssAndroidAbi"], second);
        Assert.Equal(("x86_64-linux-android", "x86_64"), (x64["_AbyssAndroidRust"], x64["_AbyssAndroidAbi"]));
        Assert.Equal("\"arm64-v8a\"", Evaluated(["_AbyssAndroidAbis", "_AbyssAndroidRust"], android)["_AbyssAndroidAbis"]);

        // Compiled for .NET's Android, its HttpClient on its own handler, as no game has .NET's Android apps' other.
        Dictionary<string, string> runtime = Evaluated(["RuntimeIdentifier", "UseNativeHttpHandler"], android);
        Assert.Equal(("android-arm64", "false"), (runtime["RuntimeIdentifier"], runtime["UseNativeHttpHandler"]));

        Add("acme.stone", "native/linux-x64/libstone.so");
        (int exit, string output, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. android]);
        Assert.NotEqual(0, exit);
        Assert.Contains("cannot be built for Android, as a phone could not make the native calls of its packages with no native library built for Android (native/android-arm64): acme.stone.", output, StringComparison.Ordinal);

        string[] Called() => [.. EvaluatedItems("DirectPInvoke", android).Order(StringComparer.Ordinal)];

        void Add(string package, params string[] files)
        {
            foreach (string file in files)
            {
                string path = Path.Combine(_game, "packages", package, file.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file);
            }
        }
    }

    /// <summary>
    /// Built for Android, a package with Android code is a module of the app's Gradle project: its
    /// android folder's Java, manifest and resources read where they lie, the Maven libraries its
    /// manifest names, its android/libs compiled against and carried by the app; beside the engine's
    /// Java, which the app and every package's module use. A package without is no module, one taken
    /// away loses its, and a library at no exact version stops the build, by its name. Its manifest
    /// and resources naming the project's settings are read where the editor wrote them filled; with
    /// none written there, they stop the build, by their names.
    /// </summary>
    [Fact]
    public void APackagesAndroidCodeIsAModuleOfTheApp()
    {
        string[] project = [Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssAndroidProject", "-p:AbyssPlayer=true", "-p:AbyssPlayerAndroid=true",
            "-p:AbyssAndroidPackage=net.example.rock", "-p:AbyssPlayerName=Rock", "-p:AbyssAndroidSdk=C:\\android"];
        Manifest("acme.rock", """, "android": { "dependencies": ["com.android.billingclient:billing:8.0.0"] }""");
        Add("acme.rock", "android/java/acme/rock/Rock.java", "android/AndroidManifest.xml", "android/res/values/rock.xml", "android/libs/stone.aar");
        Manifest("acme.fx-pack", """, "android": { "namespace": "acme.fxpack" }""");
        Add("acme.fx-pack", "android/java/acme/fxpack/Fx.java");
        Manifest("acme.paper", string.Empty);
        Add("acme.paper", "scripts/Paper.cs");

        (int exit, string output, _) = MsBuild(project);
        Assert.True(exit == 0, output);
        string app = Path.Combine(_game, "obj", "android");
        string settings = File.ReadAllText(Path.Combine(app, "settings.gradle.kts"));
        Assert.Contains("include(\":abyss\")", settings, StringComparison.Ordinal);
        Assert.Contains("include(\":acme_rock\")\nproject(\":acme_rock\").projectDir = file(\"packages/acme.rock\")", settings, StringComparison.Ordinal);
        Assert.Contains("include(\":acme_fx-pack\")", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("paper", settings, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(app, "abyss", "src", "main", "java", "net", "abyssengine", "Abyss.java")));
        Assert.True(File.Exists(Path.Combine(app, "abyss", "src", "main", "java", "net", "abyssengine", "Reply.java")));
        Assert.True(File.Exists(Path.Combine(app, "src", "main", "java", "net", "abyssengine", "AbyssActivity.java")));

        string packages = Path.Combine(_game, "packages").Replace('\\', '/');
        string rock = File.ReadAllText(Path.Combine(app, "packages", "acme.rock", "build.gradle.kts"));
        Assert.Contains("namespace = \"acme.rock\"", rock, StringComparison.Ordinal);
        Assert.Contains($"java.directories.add(\"{packages}/acme.rock/android/java\")", rock, StringComparison.Ordinal);
        Assert.Contains($"res.directories.add(\"{packages}/acme.rock/android/res\")", rock, StringComparison.Ordinal);
        Assert.Contains($"manifest.srcFile(\"{packages}/acme.rock/android/AndroidManifest.xml\")", rock, StringComparison.Ordinal);
        Assert.Contains("implementation(project(\":abyss\"))", rock, StringComparison.Ordinal);
        Assert.Contains("implementation(\"com.android.billingclient:billing:8.0.0\")", rock, StringComparison.Ordinal);
        Assert.Contains($"compileOnly(fileTree(mapOf(\"dir\" to \"{packages}/acme.rock/android/libs\"", rock, StringComparison.Ordinal);
        string fx = File.ReadAllText(Path.Combine(app, "packages", "acme.fx-pack", "build.gradle.kts"));
        Assert.Contains("namespace = \"acme.fxpack\"", fx, StringComparison.Ordinal);
        Assert.DoesNotContain("manifest.srcFile", fx, StringComparison.Ordinal);

        string build = File.ReadAllText(Path.Combine(app, "build.gradle.kts"));
        Assert.Contains("applicationId = \"net.example.rock\"", build, StringComparison.Ordinal);
        Assert.Contains("compileSdk = 36", build, StringComparison.Ordinal);
        Assert.Contains("minSdk = 26", build, StringComparison.Ordinal);
        Assert.Contains("implementation(fileTree(mapOf(\"dir\" to \"dotnet\", \"include\" to listOf(\"*.jar\"))))", build, StringComparison.Ordinal);
        Assert.Contains("implementation(project(\":acme_rock\"))", build, StringComparison.Ordinal);
        Assert.Contains($"implementation(fileTree(mapOf(\"dir\" to \"{packages}/acme.rock/android/libs\"", build, StringComparison.Ordinal);
        Assert.DoesNotContain("@ABYSS_", build + rock + fx + settings, StringComparison.Ordinal);

        // A package with Java binds its [JavaExport] methods to it by their addresses, which takes unsafe code.
        string CSharpOf(string package) => File.ReadAllText(Directory.GetFiles(Path.Combine(_game, "packages", package), "*.csproj").Single());
        Assert.Contains("<AllowUnsafeBlocks>true</AllowUnsafeBlocks>", CSharpOf("acme.rock"), StringComparison.Ordinal);
        Assert.DoesNotContain("<AllowUnsafeBlocks>true</AllowUnsafeBlocks>", CSharpOf("acme.paper"), StringComparison.Ordinal);

        Directory.Delete(Path.Combine(_game, "packages", "acme.fx-pack"), recursive: true);
        Assert.True(MsBuild(project).Exit == 0);
        Assert.False(Directory.Exists(Path.Combine(app, "packages", "acme.fx-pack")));
        Assert.DoesNotContain("fx-pack", File.ReadAllText(Path.Combine(app, "settings.gradle.kts")), StringComparison.Ordinal);

        Manifest("acme.rock", """, "android": { "dependencies": ["com.android.billingclient:billing:8.+"] }""");
        (exit, output, _) = MsBuild(project);
        Assert.NotEqual(0, exit);
        Assert.Contains("acme.rock's Android library 'com.android.billingclient:billing:8.+' is not group:name:version with one exact version", output, StringComparison.Ordinal);
        Directory.Delete(Path.Combine(_game, "packages", "acme.rock"), recursive: true);

        // A package's manifest and resources naming the project's settings, or keeping an element by
        // them, are read where the editor wrote them filled, in place of its own; with none written,
        // the build stops.
        Manifest("acme.games", string.Empty);
        Add("acme.games", "android/res/values/colors.xml");
        File.WriteAllText(Path.Combine(_game, "packages", "acme.games", "android", "AndroidManifest.xml"), "<manifest><x a=\"$(settings:games.ProjectId)\" /></manifest>");
        Directory.CreateDirectory(Path.Combine(_game, "packages", "acme.games", "android", "res", "values"));
        File.WriteAllText(Path.Combine(_game, "packages", "acme.games", "android", "res", "values", "ids.xml"), "<resources xmlns:abyss=\"https://abyssengine.net/android\"><string name=\"id\" abyss:if=\"true\">42</string></resources>");
        (exit, output, _) = MsBuild(project);
        Assert.NotEqual(0, exit);
        Assert.Contains("acme.games's android/AndroidManifest.xml, android/res/values/ids.xml name the project's settings, $(settings:...) or abyss:if, which only the editor reads as it builds the game", output, StringComparison.Ordinal);

        string filled = Path.Combine(_game, "cache", "build", "android-packages");
        Directory.CreateDirectory(Path.Combine(filled, "acme.games", "res", "values"));
        File.WriteAllText(Path.Combine(filled, "acme.games", "AndroidManifest.xml"), "<manifest><x a=\"42\" /></manifest>");
        File.WriteAllText(Path.Combine(filled, "acme.games", "res", "values", "ids.xml"), "<resources><string name=\"id\">42</string></resources>");
        (exit, output, _) = MsBuild([.. project, $"-p:AbyssAndroidFilled={filled}"]);
        Assert.True(exit == 0, output);
        string games = File.ReadAllText(Path.Combine(app, "packages", "acme.games", "build.gradle.kts"));
        Assert.Contains($"res.directories.add(\"{filled.Replace('\\', '/')}/acme.games/res\")", games, StringComparison.Ordinal);
        Assert.Contains($"manifest.srcFile(\"{filled.Replace('\\', '/')}/acme.games/AndroidManifest.xml\")", games, StringComparison.Ordinal);

        void Manifest(string package, string more)
        {
            string path = Path.Combine(_game, "packages", package, "package.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $$"""{ "abyssPackage": 1, "id": "{{package}}", "version": "1.0.0"{{more}} }""");
        }

        void Add(string package, params string[] files)
        {
            foreach (string file in files)
            {
                string path = Path.Combine(_game, "packages", package, file.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file);
            }
        }
    }

    /// <summary>
    /// Built for iOS, a game calls each of its packages' libraries built for the runtime straight, as
    /// lib&lt;name&gt;.a's &lt;name&gt;, which its build links into its executable; and a package with
    /// native libraries but none for the runtime stops the build, by its name, as the app could not
    /// make its calls. For the Simulator, the Simulator's Rust target and clang's runtime library for
    /// it; for a device, a device's; iOS 18 the oldest either runs on, which cargo is told; and the
    /// game's C# compiled from NativeAOT's runtime pack, which needs no workload.
    /// </summary>
    [Fact]
    public void APackagesLibrariesForIOSAreCalledStraightAndOneWithoutThemStopsTheBuild()
    {
        string[] simulator = ["-t:AbyssIOSNatives", "-p:AbyssPlayer=true", "-p:AbyssPlayerIOS=true", "-p:RuntimeIdentifier=iossimulator-arm64"];
        string[] before = Called();
        Assert.DoesNotContain("rock", before);

        Add("acme.rock", "native/osx-arm64/librock.dylib", "native/ios-arm64/librock.a", "native/iossimulator-arm64/librock.a", "native/LICENSE.txt");
        Add("acme.paper", "scripts/Paper.cs");
        Assert.Equal([.. before.Append("rock").Order(StringComparer.Ordinal)], Called());
        Assert.Equal(
            ["packages/acme.rock/native/iossimulator-arm64/librock.a"],
            [.. EvaluatedItems("AbyssIOSNative", simulator).Select(item => Path.GetRelativePath(_game, item).Replace('\\', '/'))]);

        string[] read = ["AbyssPlayerRustTarget", "AbyssPlayerClangRuntime", "AppleMinOSVersion", "AbyssPlayerCargoEnvironment", "PublishAotUsingRuntimePack", "DefineConstants"];
        Dictionary<string, string> sim = Evaluated(read, simulator[1..]);
        Assert.Equal(
            ("aarch64-apple-ios-sim", "iossim", "18.0", "IPHONEOS_DEPLOYMENT_TARGET=18.0", "true"),
            (sim["AbyssPlayerRustTarget"], sim["AbyssPlayerClangRuntime"], sim["AppleMinOSVersion"], sim["AbyssPlayerCargoEnvironment"], sim["PublishAotUsingRuntimePack"]));
        Assert.Contains("ABYSS_IOS", sim["DefineConstants"], StringComparison.Ordinal);
        Dictionary<string, string> device = Evaluated(read, "-p:AbyssPlayer=true", "-p:AbyssPlayerIOS=true", "-p:RuntimeIdentifier=ios-arm64");
        Assert.Equal(("aarch64-apple-ios", "ios"), (device["AbyssPlayerRustTarget"], device["AbyssPlayerClangRuntime"]));
        Assert.Equal(string.Empty, Evaluated(["AbyssPlayerRustTarget", "AbyssPlayerCargoEnvironment"], "-p:AbyssPlayer=true")["AbyssPlayerRustTarget"]);

        Add("acme.stone", "native/osx-arm64/libstone.dylib");
        (int exit, string output, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. simulator]);
        Assert.NotEqual(0, exit);
        Assert.Contains("cannot be built for iossimulator-arm64, as the app could not make the native calls of its packages with no native library built for it (native/iossimulator-arm64): acme.stone.", output, StringComparison.Ordinal);

        string[] Called() => [.. EvaluatedItems("DirectPInvoke", simulator).Order(StringComparer.Ordinal)];

        void Add(string package, params string[] files)
        {
            foreach (string file in files)
            {
                string path = Path.Combine(_game, "packages", package, file.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file);
            }
        }
    }

    /// <summary>
    /// Built for iOS, a package's Swift - ios/swift and the folders under it - is one module of the
    /// app's, named after the package's namespace, compiled for the runtime into lib&lt;module&gt;.a,
    /// which the executable links and the C# calls straight, a package's compiled with ABYSS_IOS as the
    /// game's is; the frameworks the packages name
    /// are linked once each, a package's that has no Swift too. A framework that is no framework's
    /// name, or two packages whose Swift would be one module, stop the build, by name; on a Mac with
    /// Xcode the module is compiled, and swiftc's errors stop the build, by file and line.
    /// </summary>
    [Fact]
    public void APackagesSwiftIsAModuleTheAppLinks()
    {
        string[] simulator = ["-p:AbyssPlayer=true", "-p:AbyssPlayerIOS=true", "-p:RuntimeIdentifier=iossimulator-arm64"];
        string[] modules = ["-t:AbyssIOSSwiftModules", .. simulator];
        Manifest("acme.billing", """, "ios": { "frameworks": ["StoreKit", "GameKit", "StoreKit"] }""");
        Add("acme.billing", "ios/swift/Billing.swift", """
            import StoreKit
            public enum Billing { static func offered() -> Bool { AppStore.canMakePayments && Shelf.name == "shelf" } }
            @_cdecl("acme_billing_offered") public func acme_billing_offered() -> Bool { Billing.offered() }
            """);
        Add("acme.billing", "ios/swift/Store/Shelf.swift", "enum Shelf { static let name = \"shelf\" }");
        Manifest("acme.score", """, "ios": { "frameworks": ["GameKit", "AuthenticationServices"] }""");
        Manifest("acme.paper", string.Empty);
        Add("acme.paper", "scripts/Paper.cs", "namespace Acme.Paper;");

        Assert.Equal("AcmeBilling", Assert.Single(EvaluatedItems("AbyssSwiftModule", modules)));
        Assert.Equal(["StoreKit", "GameKit", "AuthenticationServices"], EvaluatedItems("AbyssIOSFramework", modules));
        Dictionary<string, string> package = Properties(Path.Combine(_game, "packages", "acme.billing", "Acme.Billing.csproj"), ["DefineConstants", "RootNamespace"], simulator);
        Assert.Contains("ABYSS_IOS", package["DefineConstants"], StringComparison.Ordinal);

        if (OperatingSystem.IsMacOS() && Abyss.Editor.ViewModels.IOSBuildSupport.Find(out _) is { } xcode)
        {
            Dictionary<string, string> environment = new() { ["DEVELOPER_DIR"] = xcode.Developer };
            (int built, string said, string errors) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssIOSSwift", "-getItem:DirectPInvoke", "-getItem:AbyssPlayerSystem", .. simulator], environment);
            Assert.True(built == 0, said + errors);
            using (JsonDocument read = JsonDocument.Parse(said))
            {
                JsonElement items = read.RootElement.GetProperty("Items");
                Assert.Contains("AcmeBilling", items.GetProperty("DirectPInvoke").EnumerateArray().Select(item => item.GetProperty("Identity").GetString()));
                string[] linked = [.. items.GetProperty("AbyssPlayerSystem").EnumerateArray().Select(item => item.GetProperty("Identity").GetString()!)];
                Assert.Equal(["-Wl,-framework,StoreKit", "-Wl,-framework,GameKit", "-Wl,-framework,AuthenticationServices"], linked.Skip(2));
                Assert.EndsWith("/lib/swift/iphonesimulator", linked[1], StringComparison.Ordinal);
                Assert.StartsWith("-L", linked[1], StringComparison.Ordinal);
                Assert.Equal("libAbyssSwift.a", Path.GetFileName(linked[0]));
                Assert.Contains("iossimulator-arm64", linked[0], StringComparison.Ordinal);
                Assert.True(File.Exists(linked[0]));
            }

            Add("acme.billing", "ios/swift/Store/Shelf.swift", "enum Shelf { static let name: Int = \"shelf\" }");
            (built, said, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssIOSSwift", .. simulator], environment);
            Assert.NotEqual(0, built);
            Assert.Matches(@"acme\.billing/ios/swift/[A-Za-z/]+\.swift:\d+:\d+: error: ", said);
        }

        Manifest("acme.other", """, "namespace": "AcmeBilling", "ios": {}""");
        Add("acme.other", "ios/swift/Other.swift", "enum Other {}");
        (int exit, string output, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. modules]);
        Assert.NotEqual(0, exit);
        Assert.Contains("acme.billing and acme.other compile their Swift as the same module, AcmeBilling", output, StringComparison.Ordinal);
        Directory.Delete(Path.Combine(_game, "packages", "acme.other"), recursive: true);

        Manifest("acme.score", """, "ios": { "frameworks": ["Game Kit"] }""");
        (exit, output, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. modules]);
        Assert.NotEqual(0, exit);
        Assert.Contains("acme.score's iOS framework 'Game Kit' is not a framework's name", output, StringComparison.Ordinal);

        void Manifest(string package, string more)
        {
            string path = Path.Combine(_game, "packages", package, "package.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $$"""{ "abyssPackage": 1, "id": "{{package}}", "version": "1.0.0"{{more}} }""");
        }

        void Add(string package, string file, string text)
        {
            string path = Path.Combine(_game, "packages", package, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }

    /// <summary>
    /// Built for iOS, the Swift the engine writes for a package's [SwiftImport] methods - taken from
    /// between its marks in SwiftGlue.g.cs, where the compiler wrote the package's generated sources -
    /// is a file of the package's module, compiled with its own Swift; a package with none of its own is
    /// a module of that alone; and one whose methods call no Swift any longer has nothing of it left.
    /// On a Mac with Xcode, the module is compiled, and the Swift written calling what the package does
    /// not have stops the build, by swiftc's error in it.
    /// </summary>
    [Fact]
    public void APackagesSwiftImportsAreCompiledWithItsSwift()
    {
        string[] simulator = ["-p:AbyssPlayer=true", "-p:AbyssPlayerIOS=true", "-p:RuntimeIdentifier=iossimulator-arm64"];
        string[] modules = ["-t:AbyssIOSSwiftModules", .. simulator];
        Manifest("acme.billing", string.Empty);
        Add("acme.billing", "ios/swift/Billing.swift", "enum Billing { static func owned() -> Int32 { 3 } }");
        Manifest("acme.score", """, "ios": { "frameworks": ["GameKit"] }""");
        const string Calls = "public func calls() -> Int32 { Billing.owned() }\n";
        Generated("acme.billing", Calls);
        Generated("acme.score", "public func scores() -> Int32 { 7 }\n");

        Assert.Equal(["AcmeBilling", "AcmeScore"], EvaluatedItems("AbyssSwiftModule", modules).Order(StringComparer.Ordinal));
        string[] glue = [.. Directory.GetFiles(Path.Combine(_game, "obj"), "__AbyssGlue.swift", SearchOption.AllDirectories).Select(file => file.Replace('\\', '/'))];
        Assert.Equal(Calls, File.ReadAllText(Assert.Single(glue, file => file.EndsWith("/swift/AcmeBilling/__AbyssGlue.swift", StringComparison.Ordinal))));
        string score = Assert.Single(glue, file => file.EndsWith("/swift/AcmeScore/__AbyssGlue.swift", StringComparison.Ordinal));

        Generated("acme.score", string.Empty);
        Assert.Equal(["AcmeBilling"], EvaluatedItems("AbyssSwiftModule", modules));
        Assert.False(File.Exists(score));

        if (OperatingSystem.IsMacOS() && Abyss.Editor.ViewModels.IOSBuildSupport.Find(out _) is { } xcode)
        {
            Dictionary<string, string> environment = new() { ["DEVELOPER_DIR"] = xcode.Developer };
            (int built, string said, string errors) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssIOSSwift", .. simulator], environment);
            Assert.True(built == 0, said + errors);

            Generated("acme.billing", "public func calls() -> Int32 { Billing.counted() }\n");
            (built, said, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssIOSSwift", .. simulator], environment);
            Assert.NotEqual(0, built);
            Assert.Matches(@"AcmeBilling/__AbyssGlue\.swift:1:\d+: error: type 'Billing' has no member 'counted'", said);
        }

        void Manifest(string package, string more)
        {
            string path = Path.Combine(_game, "packages", package, "package.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $$"""{ "abyssPackage": 1, "id": "{{package}}", "version": "1.0.0"{{more}} }""");
        }

        void Add(string package, string file, string text)
        {
            string path = Path.Combine(_game, "packages", package, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        // SwiftGlue.g.cs as the compiler writes a package's, its Swift between SwiftGenerator's marks.
        void Generated(string package, string swift)
        {
            string path = Path.Combine(_game, "obj", "packages", package, "obj", "abyss-generated", "Abyss.SourceGenerators", "Abyss.SourceGenerators.SwiftGenerator", "SwiftGlue.g.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "// <auto-generated/>\n/*abyss:swift\n" + swift + "abyss:swift*/\n");
        }
    }

    /// <summary>
    /// For the Simulator, the entitlements the editor writes are linked into the executable's
    /// __TEXT,__entitlements section, where the Simulator reads them: their path given escaped and
    /// each linker argument apart, so a path with a comma holds; a file that is not there stops the
    /// build; and a device's build, signed with them, links none.
    /// </summary>
    [Fact]
    public void TheSimulatorsEntitlementsAreLinkedIntoTheExecutable()
    {
        string entitlements = Path.Combine(_game, "signing, for the Simulator", "simulator.entitlements");
        Directory.CreateDirectory(Path.GetDirectoryName(entitlements)!);
        File.WriteAllText(entitlements, "<plist version=\"1.0\"><dict/></plist>\n");
        string[] simulator = ["-t:AbyssIOSEntitlements", "-p:AbyssPlayer=true", "-p:AbyssPlayerIOS=true", "-p:RuntimeIdentifier=iossimulator-arm64", GameProject.EntitlementsArgument(entitlements)];

        Assert.Equal(["-Xlinker", "-sectcreate", "-Xlinker", "__TEXT", "-Xlinker", "__entitlements", "-Xlinker", entitlements], EvaluatedItems("AbyssPlayerSystem", simulator));
        Assert.Empty(EvaluatedItems("AbyssPlayerSystem", ["-t:AbyssIOSEntitlements", "-p:AbyssPlayer=true", "-p:AbyssPlayerIOS=true", "-p:RuntimeIdentifier=ios-arm64", GameProject.EntitlementsArgument(entitlements)]));

        File.Delete(entitlements);
        (int exit, string output, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. simulator]);
        Assert.NotEqual(0, exit);
        Assert.Contains($"The entitlements for the Simulator, {entitlements}, are not there.", output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A package may name a class of its Swift that the app's delegate callbacks are handed to,
    /// "ios": { "delegate": "PushDelegate" }: one that is no Swift type's name, or that a package with
    /// no Swift names, stops the build. On a Mac with Xcode, built for the Simulator: the app's delegate
    /// and its scene's written into a target of their own, which imports the package's module and
    /// makes its delegate; both in the library by their Objective-C names, which UIKit makes them by;
    /// the linker told to keep them; a class the package does not have stopping the build by swiftc's
    /// error; and none of it once no package names a delegate.
    /// </summary>
    [Fact]
    public void APackagesDelegateIsHandedTheAppsCallbacks()
    {
        string[] simulator = ["-p:AbyssPlayer=true", "-p:AbyssPlayerIOS=true", "-p:RuntimeIdentifier=iossimulator-arm64"];
        string[] modules = ["-t:AbyssIOSSwiftModules", .. simulator];
        Add("acme.push", "ios/swift/Push.swift", """
            import UIKit
            final class PushDelegate: NSObject, UIApplicationDelegate {
                func application(_ application: UIApplication, didRegisterForRemoteNotificationsWithDeviceToken deviceToken: Data) {}
            }
            """);
        foreach (string named in (ReadOnlySpan<string>)["\"Push Delegate\"", "3", "\"9Push\""])
        {
            Manifest("acme.push", $$""", "ios": { "delegate": {{named}} }""");
            (int exit, string output, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. modules]);
            Assert.NotEqual(0, exit);
            Assert.Contains("acme.push's iOS \"delegate\" is not the name of a class of its Swift", output, StringComparison.Ordinal);
        }

        Manifest("acme.push", """, "ios": { "delegate": "PushDelegate" }""");
        Manifest("acme.paper", """, "ios": { "delegate": "PaperDelegate" }""");
        (int unswift, string paper, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. modules]);
        Assert.NotEqual(0, unswift);
        Assert.Contains("acme.paper's iOS \"delegate\" names PaperDelegate, and the package has no Swift in ios/swift to declare it", paper, StringComparison.Ordinal);
        Directory.Delete(Path.Combine(_game, "packages", "acme.paper"), recursive: true);
        Assert.Equal(["AcmePush"], EvaluatedItems("AbyssSwiftModule", modules));

        if (!OperatingSystem.IsMacOS() || Abyss.Editor.ViewModels.IOSBuildSupport.Find(out _) is not { } xcode)
        {
            return;
        }

        Dictionary<string, string> environment = new() { ["DEVELOPER_DIR"] = xcode.Developer };
        (int built, string said, string errors) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssIOSSwift", "-getItem:AbyssPlayerSystem", .. simulator], environment);
        Assert.True(built == 0, said + errors);
        string library;
        using (JsonDocument read = JsonDocument.Parse(said))
        {
            string[] linked = [.. read.RootElement.GetProperty("Items").GetProperty("AbyssPlayerSystem").EnumerateArray().Select(item => item.GetProperty("Identity").GetString()!)];
            library = linked[0];
            Assert.Equal("libAbyssSwift.a", Path.GetFileName(library));
            Assert.Equal("-Wl,-u,_abyss_application_delegate", linked[1]);
        }

        string delegates = Assert.Single(Directory.GetFiles(Path.Combine(_game, "obj"), "AbyssDelegates.swift", SearchOption.AllDirectories));
        Assert.Equal("__AbyssApp", Path.GetFileName(Path.GetDirectoryName(delegates)));
        string written = File.ReadAllText(delegates);
        Assert.Contains("import UIKit\nimport AcmePush\n", written, StringComparison.Ordinal);
        Assert.Contains("            __abyssDelegateOfAcmePush(),\n", written, StringComparison.Ordinal);
        string symbols = Shell("xcrun", "nm", library);
        Assert.Contains("_OBJC_CLASS_$_AbyssApplicationDelegate", symbols, StringComparison.Ordinal);
        Assert.Contains("_OBJC_CLASS_$_AbyssSceneDelegate", symbols, StringComparison.Ordinal);
        Assert.Contains("T _abyss_application_delegate", symbols, StringComparison.Ordinal);

        Manifest("acme.push", """, "ios": { "delegate": "Missing" }""");
        (built, said, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssIOSSwift", .. simulator], environment);
        Assert.NotEqual(0, built);
        Assert.Matches(@"AcmePush/__AbyssDelegate\.swift:\d+:\d+: error: cannot find 'Missing' in scope", said);

        Manifest("acme.push", """, "ios": {}""");
        (built, said, errors) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssIOSSwift", "-getItem:AbyssPlayerSystem", .. simulator], environment);
        Assert.True(built == 0, said + errors);
        Assert.DoesNotContain("-Wl,-u,_abyss_application_delegate", said, StringComparison.Ordinal);
        Assert.False(File.Exists(delegates));
        Assert.Empty(Directory.GetFiles(Path.Combine(_game, "obj"), "__AbyssDelegate.swift", SearchOption.AllDirectories));

        void Manifest(string package, string more)
        {
            string path = Path.Combine(_game, "packages", package, "package.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $$"""{ "abyssPackage": 1, "id": "{{package}}", "version": "1.0.0"{{more}} }""");
        }

        void Add(string package, string file, string text)
        {
            string path = Path.Combine(_game, "packages", package, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        string Shell(string tool, params string[] arguments)
        {
            var start = new ProcessStartInfo(tool) { RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["DEVELOPER_DIR"] = xcode.Developer;
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start)!;
            Task<string> errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, $"{tool} {string.Join(' ', arguments)}: {output}{errors.Result}");
            return output;
        }
    }

    /// <summary>
    /// A package's Swift uses the Swift packages its package.json names, each at one exact version,
    /// and the .xcframeworks it carries in ios/frameworks: a version that is no exact one, a URL that
    /// cannot be written into Package.swift, and one URL two packages name at two versions stop the
    /// build. On a Mac with Xcode, built for the Simulator: the frameworks linked; what the app carries
    /// of them made ready beside the executable - a static one as Xcode embeds one, its privacy
    /// manifest and a library of nothing in place of its code, a dynamic one whole, which the app
    /// finds in its Frameworks - and the package's Swift calling all three.
    /// </summary>
    [Fact]
    public void APackagesSwiftUsesSwiftPackagesAndFrameworks()
    {
        string[] simulator = ["-p:AbyssPlayer=true", "-p:AbyssPlayerIOS=true", "-p:RuntimeIdentifier=iossimulator-arm64"];
        string[] modules = ["-t:AbyssIOSSwiftModules", .. simulator];
        string greeting = Path.Combine(_game, "greeting");
        string url = new Uri(greeting).AbsoluteUri;
        Manifest("acme.ads", $$$""", "ios": { "packages": [{ "url": "{{{url}}}", "version": "1.0.0", "products": ["Greeting"] }] }""");

        // A package with Swift packages and no Swift of its own is a module of them, which links them.
        Assert.Equal(["AcmeAds"], EvaluatedItems("AbyssSwiftModule", modules));
        Assert.Equal([url], EvaluatedItems("AbyssIOSSwiftPackage", modules));

        foreach ((string swift, string refused) in (ReadOnlySpan<(string, string)>)[
            ($$$"""{ "url": "{{{url}}}", "version": "1.0", "products": ["Greeting"] }""", "acme.ads's Swift package " + url + " has no exact version"),
            ($$$"""{ "url": "{{{url}}}", "version": "^1.0.0", "products": ["Greeting"] }""", "has no exact version"),
            ("""{ "url": "https://example.com/a\"b.git", "version": "1.0.0", "products": ["Greeting"] }""", "acme.ads's iOS package is not a Swift package's url"),
            ($$$"""{ "url": "{{{url}}}", "version": "1.0.0", "products": [] }""", "acme.ads's iOS package is not a Swift package's url"),
        ])
        {
            Manifest("acme.ads", $$$""", "ios": { "packages": [{{{swift}}}] }""");
            (int exit, string output, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. modules]);
            Assert.NotEqual(0, exit);
            Assert.Contains(refused, output, StringComparison.Ordinal);
        }

        Manifest("acme.ads", $$$""", "ios": { "packages": [{ "url": "{{{url}}}", "version": "1.0.0", "products": ["Greeting"] }] }""");
        Manifest("acme.stats", $$$""", "ios": { "packages": [{ "url": "{{{url}}}.git", "version": "1.1.0", "products": ["Greeting"] }] }""");
        (int twice, string versions, _) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", .. modules]);
        Assert.NotEqual(0, twice);
        Assert.Contains("acme.ads and acme.stats use the Swift package " + url + " at different versions, 1.0.0 and 1.1.0", versions, StringComparison.Ordinal);
        Directory.Delete(Path.Combine(_game, "packages", "acme.stats"), recursive: true);

        if (!OperatingSystem.IsMacOS() || Abyss.Editor.ViewModels.IOSBuildSupport.Find(out _) is not { } xcode)
        {
            return;
        }

        Dictionary<string, string> environment = new() { ["DEVELOPER_DIR"] = xcode.Developer };

        // A Swift package in a repository of its own, tagged 1.0.0, as one on GitHub is.
        Directory.CreateDirectory(Path.Combine(greeting, "Sources", "Greeting"));
        File.WriteAllText(Path.Combine(greeting, "Package.swift"), """
            // swift-tools-version:5.9
            import PackageDescription
            let package = Package(name: "Greeting", products: [.library(name: "Greeting", targets: ["Greeting"])], targets: [.target(name: "Greeting")])
            """);
        File.WriteAllText(Path.Combine(greeting, "Sources", "Greeting", "Greeting.swift"), "public enum Greeting { public static func hello() -> String { \"hello\" } }\n");
        foreach (string[] git in (string[][])[["init", "-q"], ["add", "."], ["-c", "user.name=Abyss", "-c", "user.email=tests@abyssengine.net", "commit", "-q", "-m", "Greeting"], ["tag", "1.0.0"]])
        {
            Shell(greeting, "git", git);
        }

        // Two frameworks the package carries: Stamp static, Tally dynamic, each with a privacy manifest.
        string sdk = Shell(_game, "xcrun", "--sdk", "iphonesimulator", "--show-sdk-path").Trim();
        foreach ((string name, bool dynamic) in (ReadOnlySpan<(string, bool)>)[("Stamp", false), ("Tally", true)])
        {
            string work = Path.Combine(_game, "frameworks", name);
            string framework = Path.Combine(work, name + ".framework");
            Directory.CreateDirectory(Path.Combine(framework, "Headers"));
            Directory.CreateDirectory(Path.Combine(framework, "Modules"));
            string function = name.ToLowerInvariant() + "_number";
            File.WriteAllText(Path.Combine(work, name + ".c"), $"int {function}(void) {{ return {(dynamic ? 30 : 4)}; }}\n");
            File.WriteAllText(Path.Combine(framework, "Headers", name + ".h"), $"int {function}(void);\n");
            File.WriteAllText(Path.Combine(framework, "Modules", "module.modulemap"), $"framework module {name} {{ umbrella header \"{name}.h\" export * }}\n");
            File.WriteAllText(Path.Combine(framework, "PrivacyInfo.xcprivacy"), "<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict/></plist>\n");
            File.WriteAllText(Path.Combine(framework, "Info.plist"), $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict><key>CFBundleExecutable</key><string>{name}</string><key>CFBundleIdentifier</key><string>net.abyssengine.{name.ToLowerInvariant()}</string><key>CFBundlePackageType</key><string>FMWK</string><key>CFBundleShortVersionString</key><string>1.0</string><key>CFBundleVersion</key><string>1</string><key>MinimumOSVersion</key><string>18.0</string></dict></plist>\n");
            string objects = Path.Combine(work, name + ".o");
            Shell(work, "xcrun", "--sdk", "iphonesimulator", "clang", "-c", name + ".c", "-target", "arm64-apple-ios18.0-simulator", "-isysroot", sdk, "-o", objects);
            if (dynamic)
            {
                Shell(work, "xcrun", "--sdk", "iphonesimulator", "clang", "-dynamiclib", "-target", "arm64-apple-ios18.0-simulator", "-isysroot", sdk, "-install_name", $"@rpath/{name}.framework/{name}", "-o", Path.Combine(framework, name), objects);
            }
            else
            {
                Shell(work, "xcrun", "ar", "rcs", Path.Combine(framework, name), objects);
            }

            string into = Path.Combine(_game, "packages", "acme.ads", "ios", "frameworks", name + ".xcframework");
            Directory.CreateDirectory(Path.GetDirectoryName(into)!);
            Shell(work, "xcrun", "xcodebuild", "-create-xcframework", "-framework", framework, "-output", into);
        }

        Add("acme.ads", "ios/swift/Ads.swift", """
            import Greeting
            import Stamp
            import Tally
            enum Ads { static func number() -> Int32 { Int32(Greeting.hello().count) + stamp_number() + tally_number() } }
            @_cdecl("acme_ads_number") public func acme_ads_number() -> Int32 { Ads.number() }
            """);
        string player = Path.Combine(_game, "player");
        (int built, string said, string errors) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-t:AbyssIOSSwift", "-getItem:AbyssPlayerSystem", "-getItem:AbyssSwiftFramework", $"-p:AbyssPlayerOutput={player}", .. simulator], environment);
        Assert.True(built == 0, said + errors);
        using (JsonDocument read = JsonDocument.Parse(said))
        {
            JsonElement items = read.RootElement.GetProperty("Items");
            string[] linked = [.. items.GetProperty("AbyssPlayerSystem").EnumerateArray().Select(item => item.GetProperty("Identity").GetString()!)];
            Assert.Equal("libAbyssSwift.a", Path.GetFileName(linked[0]));
            Assert.EndsWith("/lib/swift/iphonesimulator", linked[1], StringComparison.Ordinal);
            Assert.StartsWith("-F", linked[2], StringComparison.Ordinal);
            Assert.Equal(["-Wl,-framework,Stamp", "-Wl,-framework,Tally", "-Wl,-rpath,@executable_path/Frameworks", "-lc++"], linked.Skip(3));
            Assert.Equal(
                [("Stamp", "false"), ("Tally", "true")],
                items.GetProperty("AbyssSwiftFramework").EnumerateArray().Select(item => (item.GetProperty("Identity").GetString()!, item.GetProperty("Dynamic").GetString()!)));
        }

        string carried = Path.Combine(player, "ios-embed", "Frameworks");
        Assert.Equal(["Info.plist", "PrivacyInfo.xcprivacy", "Stamp"], Directory.GetFileSystemEntries(Path.Combine(carried, "Stamp.framework")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Contains("dynamically linked shared library", Shell(_game, "file", Path.Combine(carried, "Stamp.framework", "Stamp")), StringComparison.Ordinal);
        Assert.Equal(["Info.plist", "PrivacyInfo.xcprivacy", "Tally"], Directory.GetFileSystemEntries(Path.Combine(carried, "Tally.framework")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Contains("tally_number", Shell(_game, "xcrun", "nm", Path.Combine(carried, "Tally.framework", "Tally")), StringComparison.Ordinal);
        Assert.DoesNotContain("stamp_number", Shell(_game, "xcrun", "nm", Path.Combine(carried, "Stamp.framework", "Stamp")), StringComparison.Ordinal);

        void Manifest(string package, string more)
        {
            string path = Path.Combine(_game, "packages", package, "package.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $$"""{ "abyssPackage": 1, "id": "{{package}}", "version": "1.0.0"{{more}} }""");
        }

        void Add(string package, string file, string text)
        {
            string path = Path.Combine(_game, "packages", package, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        string Shell(string folder, string tool, params string[] arguments)
        {
            var start = new ProcessStartInfo(tool) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["DEVELOPER_DIR"] = xcode.Developer;
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start)!;
            Task<string> errors = process.StandardError.ReadToEndAsync();
            string written = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, $"{tool} {string.Join(' ', arguments)}: {written}{errors.Result}");
            return written;
        }
    }

    /// <summary>
    /// A game built for the web restores into obj/web, apart from the obj its editor's builds and an
    /// IDE restore into, as an IDE with the game open restored obj again within seconds of a web
    /// build's restore there, its compiler gone; its build's own files stay in obj. A game alone, by
    /// its settings/project.json: a desktop's restore stays, and so does a project's that is no game.
    /// As the repository's sample is read, and before .NET's SDK in the engine's SDK.
    /// </summary>
    [Fact]
    public void AGameBuiltForTheWebRestoresApartFromItsObj()
    {
        string engine = Path.Combine(Repository(), "dotnet");
        string project = Path.Combine(_game, "Restored Game.csproj");
        File.WriteAllText(project, $"""
            <Project>
              <Import Project="{Path.Combine(engine, "build", "Abyss.Web.props")}" />
              <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
            </Project>
            """);
        string[] web = ["-p:AbyssPlayer=true", "-p:AbyssPlayerWeb=true"];

        Assert.Equal("obj/project.assets.json", Assets(project, web));
        Directory.CreateDirectory(Path.GetDirectoryName(ProjectStamp.FileIn(_game))!);
        File.WriteAllText(ProjectStamp.FileIn(_game), "{}");
        Assert.Equal("obj/web/project.assets.json", Assets(project, web));
        Assert.Equal("obj/project.assets.json", Assets(project, "-p:AbyssPlayer=true"));
        Assert.Equal("obj\\", Properties(project, ["BaseIntermediateOutputPath", "ProjectAssetsFile"], web)["BaseIntermediateOutputPath"]);

        string sample = Path.Combine(engine, "samples", "Abyss.Orbit");
        Assert.Equal("obj/web/project.assets.json", Assets(Path.Combine(sample, "Abyss.Orbit.csproj"), web));
        Assert.Equal("obj/project.assets.json", Assets(Path.Combine(sample, "Abyss.Orbit.csproj")));

        string sdk = File.ReadAllText(Path.Combine(engine, "sdk", "Sdk", "Sdk.props"));
        int read = sdk.IndexOf("dotnet\\build\\Abyss.Web.props\"", StringComparison.Ordinal);
        Assert.InRange(read, 0, sdk.IndexOf("<Import Project=\"Sdk.props\" Sdk=\"Microsoft.NET.Sdk\" />", StringComparison.Ordinal));

        // Where its assets file is, from the project's folder: asked with another, as MSBuild answers one alone without JSON.
        string Assets(string file, params string[] more) =>
            Path.GetRelativePath(Path.GetDirectoryName(file)!, Properties(file, ["ProjectAssetsFile", "MSBuildProjectExtensionsPath"], more)["ProjectAssetsFile"]).Replace('\\', '/');
    }

    /// <summary>What a build put back is read from its report once, a line each, the report taken away; nothing where it has none.</summary>
    [Fact]
    public void WhatABuildPutBackIsReadOnce()
    {
        string report = Path.Combine(_game, "obj", "packages-restored.txt");
        Assert.Empty(GameProject.TakeRestored(report));

        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllLines(report, ["put back acme.rock 1.0.0 from the registry", "", "moved abyss.math from 1.0.0 to 1.1.0"]);
        Assert.Equal(["put back acme.rock 1.0.0 from the registry", "moved abyss.math from 1.0.0 to 1.1.0"], GameProject.TakeRestored(report));
        Assert.False(File.Exists(report));
        Assert.Empty(GameProject.TakeRestored(report));
    }

    /// <summary>The items of the game's project named <paramref name="name"/>, as MSBuild has them with <paramref name="more"/>, a target it names run: each as it is given, relative to the game.</summary>
    private List<string> EvaluatedItems(string name, params string[] more)
    {
        (int exit, string output, string errors) = MsBuild([Path.Combine(_game, "Built Game.csproj"), "-nologo", "-getItem:" + name, .. more]);
        Assert.True(exit == 0, output + errors);

        using JsonDocument read = JsonDocument.Parse(output);
        return [.. read.RootElement.GetProperty("Items").GetProperty(name).EnumerateArray().Select(item => item.GetProperty("Identity").GetString()!)];
    }

    private Dictionary<string, string> Evaluated(string[] names, params string[] more) => Properties(Path.Combine(_game, "Built Game.csproj"), names, more);

    /// <summary>The properties <paramref name="names"/> as <paramref name="project"/> gives them, nothing built.</summary>
    private Dictionary<string, string> Properties(string project, string[] names, params string[] more)
    {
        (int exit, string output, string errors) = MsBuild([project, "-nologo", .. names.Select(name => "-getProperty:" + name), .. more]);
        Assert.True(exit == 0, output + errors);

        using JsonDocument read = JsonDocument.Parse(output);
        return read.RootElement.GetProperty("Properties").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString() ?? string.Empty, StringComparer.Ordinal);
    }

    /// <summary>
    /// MSBuild run in the game's folder with <paramref name="arguments"/>, outside the test's own
    /// build, and <paramref name="environment"/>'s variables set: its exit code, what it wrote to its
    /// output, and its errors.
    /// </summary>
    private (int Exit, string Output, string Errors) MsBuild(IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? environment = null)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host && File.Exists(host) ? host : "dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _game,
        };
        start.ArgumentList.Add("msbuild");
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string variable in start.Environment.Keys.Where(key => key.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) || key.Equals("DOTNET_HOST_PATH", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(variable);
        }

        foreach ((string variable, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[variable] = value;
        }

        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, errors.Result);
    }

    /// <summary>
    /// Each crate patched until its next release (rust/patches) is the version the engine's lock
    /// names, so a game's player builds with it, where cargo would pass a patch of another version
    /// over with a warning and build the published one; an iPhone's app patches winit with its
    /// folder there, which an iOS 27 SDK's app launches only with; and an Android game patches
    /// wgpu-hal, without which Mali's and Adreno's drivers end it as it draws, and bevy_render,
    /// without which a Mali GPU sometimes draws whole tiles black for a frame.
    /// </summary>
    [Fact]
    public void EachPatchedCrateIsTheVersionTheEngineLocks()
    {
        string rust = Path.Combine(Repository(), "rust");
        string locked = File.ReadAllText(Path.Combine(rust, "Cargo.lock")).ReplaceLineEndings("\n");
        string[] patched = Directory.GetDirectories(Path.Combine(rust, "patches"));
        Assert.Contains(patched, folder => Path.GetFileName(folder) == "winit");
        foreach (string folder in patched)
        {
            string name = Path.GetFileName(folder);
            string version = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(folder, "Cargo.toml")), "^version = \"([^\"]+)\"", System.Text.RegularExpressions.RegexOptions.Multiline).Groups[1].Value;
            Assert.Contains($"name = \"{name}\"\nversion = \"{version}\"\n", locked, StringComparison.Ordinal);
        }

        string ios = File.ReadAllText(Path.Combine(Repository(), "dotnet", "build", "player", "ios-patch.toml"));
        Assert.Contains("[patch.crates-io]\nwinit = { path = '@ABYSS_RUST@patches/winit' }", ios.ReplaceLineEndings("\n"), StringComparison.Ordinal);

        Assert.Contains(patched, folder => Path.GetFileName(folder) == "bevy_render");
        string android = File.ReadAllText(Path.Combine(Repository(), "dotnet", "build", "player-android", "Cargo.toml.in"));
        Assert.Contains(
            "[patch.crates-io]\nwgpu-hal = { path = '@ABYSS_PLAYER@/../../patches/wgpu-hal' }\nbevy_render = { path = '@ABYSS_PLAYER@/../../patches/bevy_render' }\n",
            android.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Each crate patched in rust/patches is in CREDITS.md at its version and said there to be changed:
    /// Apache-2.0, section 4(b), asks a work that changes another's files to say it changed them.
    /// </summary>
    [Fact]
    public void EachPatchedCrateIsInTheCreditsAsChanged()
    {
        string credits = File.ReadAllText(Path.Combine(Repository(), "CREDITS.md")).ReplaceLineEndings("\n");
        foreach (string folder in Directory.GetDirectories(Path.Combine(Repository(), "rust", "patches")))
        {
            string name = Path.GetFileName(folder);
            string version = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(folder, "Cargo.toml")), "^version = \"([^\"]+)\"", System.Text.RegularExpressions.RegexOptions.Multiline).Groups[1].Value;
            Assert.Contains($"| `rust/patches/{name}` | {version} |", credits, StringComparison.Ordinal);
            Assert.Contains($"\n- **{name} is changed**: ", credits, StringComparison.Ordinal);
        }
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
