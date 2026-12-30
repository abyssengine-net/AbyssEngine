using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Opening a game: finding its project, building it, and loading what it declares into the editor.
/// </summary>
/// <remarks>
/// <para>
/// The game is <c>dotnet/samples/Abyss.Orbit</c>, built for real by the SDK, the way the editor
/// builds one. What these tests cannot do is load its native library: this process already has the
/// engine's, and a process loads one engine for its life - which is why the editor chooses before
/// its first call, and why <c>Abyss.Game.Tests</c> is a process of its own. The game's C# needs no
/// Rust, so its components are registered here in a world of the engine's own library.
/// </para>
/// </remarks>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class GameProjectTests
{
    /// <summary>Where the repository is, found from where the tests run rather than assumed.</summary>
    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }

    private static string Sample() => Path.Combine(Repository(), "dotnet", "samples", "Abyss.Orbit");

    private static string Scratch()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-game-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>The command line says which game and which scene, and anything else is kept to be said.</summary>
    [Fact]
    public void TheCommandLineNamesAGameAndAScene()
    {
        Launch both = Launch.Read(["--project", "games/orbit", "--scene", "scenes/orbit.scene"]);
        Assert.Equal("games/orbit", both.Project);
        Assert.Equal("scenes/orbit.scene", both.Scene);
        Assert.Empty(both.Problems);

        Launch none = Launch.Read([]);
        Assert.Null(none.Project);
        Assert.Empty(none.Problems);

        Launch wrong = Launch.Read(["--project", "--scene", "a.json", "--fast"]);
        Assert.Null(wrong.Project);
        Assert.Equal("a.json", wrong.Scene);
        Assert.Collection(
            wrong.Problems,
            problem => Assert.Contains("--project needs a path", problem, StringComparison.Ordinal),
            problem => Assert.Contains("'--fast'", problem, StringComparison.Ordinal));
    }

    /// <summary>
    /// The command line is read as .NET's parser reads one: a switch joined to its value by = or :,
    /// a path that starts with @ kept as a path rather than read as a file of switches, and neither
    /// help nor a --version of the parser's own - --help is a switch the editor does not know, and
    /// --version is the build's, which needs a version after it.
    /// </summary>
    [Fact]
    public void TheCommandLineIsReadAsDotNetReadsOne()
    {
        Launch joined = Launch.Read(["--project=games/orbit", "--scene:scenes/orbit.scene"]);
        Assert.Equal(("games/orbit", "scenes/orbit.scene"), (joined.Project, joined.Scene));
        Assert.Empty(joined.Problems);

        Assert.Equal("@games/orbit", Launch.Read(["--project", "@games/orbit"]).Project);
        Assert.Contains("'--help'", Assert.Single(Launch.Read(["--help"]).Problems), StringComparison.Ordinal);
        Assert.Equal("--version needs a version after it.", Assert.Single(Launch.Read(["--version"]).Problems));
        Assert.Equal("--profile needs a Build Profile's id after it.", Assert.Single(Launch.Read(["--build", "--profile"]).Problems));
    }

    /// <summary>
    /// The command line can tell a build its Version, its Android version code and its iOS build
    /// number past what Player says, each from its switch; a version that is not whole numbers between
    /// dots, or a code Google Play or a number App Store Connect does not take, is a problem to say,
    /// and none given is nothing told.
    /// </summary>
    [Fact]
    public void TheCommandLineTellsABuildItsVersionAndVersionCode()
    {
        Launch told = Launch.Read(["--project", "games/orbit", "--build", "--profile", "android", "--version", "1.4.0", "--android-version-code", "57"]);
        Assert.Empty(told.Problems);
        Assert.Equal(new BuildOverrides("1.4.0", "--version", 57, "--android-version-code"), told.Overrides);

        Assert.True(Launch.Read(["--build"]).Overrides.SaysNothing);

        Launch numbered = Launch.Read(["--build", "--profile", "ios", "--ios-build-number", "57"]);
        Assert.Empty(numbered.Problems);
        Assert.Equal(new BuildOverrides(null, null, null, null, 57, "--ios-build-number"), numbered.Overrides);
        Assert.Contains("--ios-build-number gives the build number '0'", Launch.Read(["--ios-build-number", "0"]).Problems[0], StringComparison.Ordinal);

        Launch wrong = Launch.Read(["--version", "one", "--android-version-code", "0"]);
        string both = Assert.Single(wrong.Problems);
        Assert.Contains("--version gives the version 'one'", both, StringComparison.Ordinal);
        Assert.Contains("; and --android-version-code gives the version code '0'", both, StringComparison.Ordinal);
        Assert.True(wrong.Overrides.SaysNothing);
        Assert.Contains("--version gives the version 'one'", Launch.Read(["--version", "one"]).Problems[0], StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>--ios-upload</c> has an iOS build made for App Store Connect and sent there, kept as the environment's
    /// overrides are put under it, and said in the build's log; it takes nothing after it.
    /// </summary>
    [Fact]
    public void TheCommandLineSendsAnIOSBuildToAppStoreConnect()
    {
        Launch upload = Launch.Read(["--build", "--profile", "ios", "--ios-upload", "--ios-build-number", "57"]);
        Assert.Empty(upload.Problems);
        Assert.Equal((true, 57, false), (upload.Overrides.IOSUpload, upload.Overrides.IOSBuildNumber, upload.Overrides.SaysNothing));
        Assert.True(upload.Overrides.Over(BuildOverrides.None).IOSUpload);
        Assert.True(BuildOverrides.None.Over(upload.Overrides).IOSUpload);
        Assert.EndsWith(", an iOS app sent to App Store Connect from --ios-upload", upload.Overrides.Said(), StringComparison.Ordinal);

        Assert.False(Launch.Read(["--build", "--profile", "ios"]).Overrides.IOSUpload);
        Assert.Equal("--ios-upload takes nothing after it.", Assert.Single(Launch.Read(["--build", "--ios-upload", "yes"]).Problems));
    }

    /// <summary>
    /// <c>--google-play-upload</c> has an Android build made an App Bundle and uploaded to Google Play's internal testing,
    /// or the track named after it; a track Google Play does not have is a problem.
    /// </summary>
    [Fact]
    public void TheCommandLineUploadsAnAndroidBuildToGooglePlay()
    {
        Launch internalTesting = Launch.Read(["--build", "--profile", "android", "--google-play-upload"]);
        Assert.Empty(internalTesting.Problems);
        Assert.Equal(("internal", false), (internalTesting.Overrides.GooglePlayTrack, internalTesting.Overrides.SaysNothing));
        Assert.Equal("beta", Launch.Read(["--build", "--google-play-upload", "beta"]).Overrides.GooglePlayTrack);
        Assert.Equal("production", BuildOverrides.None.Over(Launch.Read(["--build", "--google-play-upload", "production"]).Overrides).GooglePlayTrack);
        Assert.EndsWith("an App Bundle uploaded to Google Play's beta track from --google-play-upload", Launch.Read(["--build", "--google-play-upload", "beta"]).Overrides.Said(), StringComparison.Ordinal);
        Assert.Null(Launch.Read(["--build", "--profile", "android"]).Overrides.GooglePlayTrack);

        Launch nightly = Launch.Read(["--build", "--google-play-upload", "nightly"]);
        Assert.Equal("--google-play-upload takes a track of internal, alpha, beta, production, not 'nightly'.", Assert.Single(nightly.Problems));
        Assert.Null(nightly.Overrides.GooglePlayTrack);
    }

    /// <summary>
    /// A build asked for on a command line the editor did not wholly understand - a version that is not
    /// one, a code Google Play does not take, a switch it does not know - builds nothing and fails, saying
    /// why, before it looks for the game: a build machine would otherwise get the build Player says, and
    /// an exit code saying it got the one it asked for.
    /// </summary>
    [Fact]
    public void ABuildOnACommandLineNotUnderstoodBuildsNothing()
    {
        string folder = Scratch();
        TextWriter was = Console.Error;
        try
        {
            foreach (string[] args in (string[][])[["--version", "one"], ["--android-version-code", "0"], ["--plaform", "web"]])
            {
                var said = new StringWriter();
                Console.SetError(said);
                Launch launch = Launch.Read(["--project", folder, "--build", .. args]);
                Assert.NotEmpty(launch.Problems);

                Assert.Equal(1, Program.BuildWithoutWindow(launch, launch.Build!, []));
                string text = said.ToString();
                Assert.Contains(launch.Problems[0], text, StringComparison.Ordinal);
                Assert.Contains("nothing was built, as the command line was not understood", text, StringComparison.Ordinal);
                Assert.DoesNotContain(folder, text, StringComparison.Ordinal);
            }
        }
        finally
        {
            Console.SetError(was);
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The command line can ask for the game to be built into a folder, or alone into its own builds folder.</summary>
    [Fact]
    public void TheCommandLineAsksForAGameToBeBuilt()
    {
        Launch build = Launch.Read(["--project", "games/orbit", "--build", "C:/out"]);
        Assert.Equal(("games/orbit", "C:/out"), (build.Project, build.Build));
        Assert.Empty(build.Problems);

        Assert.Null(Launch.Read(["--project", "games/orbit"]).Build);

        // On its own, last or before another switch: into the game's own builds folder.
        Launch bare = Launch.Read(["--build"]);
        Assert.Equal(string.Empty, bare.Build);
        Assert.Empty(bare.Problems);
        Assert.Equal(("games/orbit", string.Empty), (Launch.Read(["--build", "--project", "games/orbit"]).Project, Launch.Read(["--build", "--project", "games/orbit"]).Build));
    }

    /// <summary>
    /// A build stopped before it ends, as the splash's close button stops one while the editor opens,
    /// ends at once, everything it started with it, and says it was not built.
    /// </summary>
    [Fact]
    public void ABuildStoppedEndsAtOnce()
    {
        GameProject game = GameProject.Find(Sample());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        GameBuild built = game.Build(new CancellationToken(canceled: true));
        Assert.False(built.Built);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"{clock.Elapsed}");
    }

    /// <summary>
    /// A restart starts the editor's own program on the game and its scene, which the command line
    /// reads back as they were, a path with spaces as one; through the .NET host, its assembly first;
    /// a scene never saved, or no game, leaves them out.
    /// </summary>
    [Fact]
    public void ARestartStartsTheEditorOnTheGameAndItsScene()
    {
        System.Diagnostics.ProcessStartInfo own = Launch.Again(@"C:\Abyss\Abyss.Editor.App.exe", @"C:\Abyss\Abyss.Editor.App.dll", @"C:\My Games\Orbit", @"C:\My Games\Orbit\assets\scenes\orbit.scene");
        Assert.Equal((@"C:\Abyss\Abyss.Editor.App.exe", false), (own.FileName, own.UseShellExecute));
        Launch read = Launch.Read([.. own.ArgumentList]);
        Assert.Equal((@"C:\My Games\Orbit", @"C:\My Games\Orbit\assets\scenes\orbit.scene"), (read.Project, read.Scene));
        Assert.Empty(read.Problems);

        string host = OperatingSystem.IsWindows() ? @"C:\dotnet\dotnet.exe" : "/usr/share/dotnet/dotnet";
        System.Diagnostics.ProcessStartInfo hosted = Launch.Again(host, @"C:\Abyss\Abyss.Editor.App.dll", "games/orbit", null);
        Assert.Equal([@"C:\Abyss\Abyss.Editor.App.dll", "--project", "games/orbit"], hosted.ArgumentList);

        Assert.Empty(Launch.Again("/usr/bin/abyss-editor", "/usr/lib/abyss/Abyss.Editor.App.dll", null, "scenes/orbit.scene").ArgumentList);
    }

    /// <summary>
    /// The sample keeps its C# where a game's goes, in <c>scripts</c> beside its assets, so the
    /// Project panel shows every file of it: none is anywhere else but the build's own folders, and
    /// a package's own <c>scripts</c>.
    /// </summary>
    [Fact]
    public void TheSamplesCSharpIsAllInItsScripts()
    {
        GameProject game = GameProject.Find(Sample());

        string[] scripts = [.. Directory.GetFiles(game.Scripts, "*.cs", SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        Assert.Equal(
            ["Character3DCheck.cs", "CharacterCheck.cs", "Door.cs", "Fox.cs", "Glow.cs", "InputCheck.cs", "InventoryView.cs", "ItemCardView.cs", "LevelButtonView.cs", "MainMenuView.cs",
                "Moons.cs", "PauseMenuView.cs", "Program.cs", "Rain.cs", "RippleCheck.cs", "SettingsView.cs", "Shimmer.cs", "SoundCheck.cs", "Swarm.cs", "TweenCheck.cs", "TweensView.cs", "Wobble.cs"],
            scripts);

        IEnumerable<string> elsewhere = Directory.GetFiles(game.Folder, "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(game.Folder, file))
            .Where(file => !file.StartsWith("scripts" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !file.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !file.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && file.Split(Path.DirectorySeparatorChar) is not [GamePackages.FolderName, _, "scripts", ..]);
        Assert.Empty(elsewhere);
    }

    /// <summary>A game is its folder or its project file, and a folder must say which project is the game.</summary>
    [Fact]
    public void AGameIsFoundByItsFolderOrItsProjectFile()
    {
        GameProject byFolder = GameProject.Find(Sample());
        Assert.Equal("Abyss.Orbit", byFolder.Name);
        Assert.Equal(Path.Combine(Sample(), "assets"), byFolder.Assets);
        Assert.Equal(Path.Combine(Sample(), "scripts"), byFolder.Scripts);

        GameProject byFile = GameProject.Find(Path.Combine(Sample(), "Abyss.Orbit.csproj"));
        Assert.Equal(byFolder.ProjectFile, byFile.ProjectFile);

        string scratch = Scratch();
        try
        {
            Assert.Contains("no game in", Assert.Throws<GameProjectException>(() => GameProject.Find(scratch)).Message, StringComparison.Ordinal);

            File.WriteAllText(Path.Combine(scratch, "One.csproj"), "<Project />");
            File.WriteAllText(Path.Combine(scratch, "Two.csproj"), "<Project />");
            Assert.Contains("2 C# project files", Assert.Throws<GameProjectException>(() => GameProject.Find(scratch)).Message, StringComparison.Ordinal);

            string notes = Path.Combine(scratch, "notes.txt");
            File.WriteAllText(notes, "not a game");
            Assert.Throws<GameProjectException>(() => GameProject.Find(notes));
            Assert.Throws<GameProjectException>(() => GameProject.Find(Path.Combine(scratch, "missing")));
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>
    /// The project file says how its scenes are written: every field where it sets
    /// <c>AbyssForceSerializeAllFields</c>, as MSBuild writes a true, and only what a load would not
    /// give back where it says nothing.
    /// </summary>
    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("", false)]
    [InlineData("false", false)]
    public void TheProjectFileSaysHowItsScenesAreWritten(string said, bool every)
    {
        string printed = $$"""
            {
              "Properties": {
                "TargetPath": "C:\\games\\orbit\\bin\\Debug\\net10.0\\Abyss.Orbit.dll",
                "AbyssGamePath": "",
                "AbyssForceSerializeAllFields": "{{said}}"
              }
            }
            """;

        GameBuild built = GameBuild.Read(0, printed, string.Empty, TimeSpan.Zero);

        Assert.True(built.Built);
        Assert.Equal(every, built.Writing.ForceSerializeAllFields);
        Assert.Null(built.RootNamespace);
    }

    /// <summary>What a build prints of the game's namespace is read, which a new script is written in.</summary>
    [Fact]
    public void ABuildSaysTheGamesNamespace()
    {
        const string Printed = """
            {
              "Properties": {
                "TargetPath": "C:\\games\\orbit\\bin\\Debug\\net10.0\\Abyss.Orbit.dll",
                "AbyssGamePath": "",
                "AbyssForceSerializeAllFields": "",
                "RootNamespace": "Abyss.Orbit"
              }
            }
            """;

        Assert.Equal("Abyss.Orbit", GameBuild.Read(0, Printed, string.Empty, TimeSpan.Zero).RootNamespace);
    }

    /// <summary>
    /// What Gradle says went wrong in an Android build is read from what the build printed, its
    /// lines in one, to where it says what to try; nothing where it said nothing of it.
    /// </summary>
    [Fact]
    public void WhatGradleSaysWentWrongIsRead()
    {
        const string Printed = """
              abyss: gradle assembleDebug, the app for Orbit
              > Task :preBuild UP-TO-DATE
              FAILURE: Build failed with an exception.

              * What went wrong:
              Could not determine the dependencies of task ':compileDebugJavaWithJavac'.
              > Failed to install the following SDK components:
                    platforms;android-36 Android SDK Platform 36

              * Try:
              > Run with --stacktrace option to get the stack trace.

              BUILD FAILED in 3s
            C:\games\orbit\Abyss.Android.targets(154,5): error MSB3073: The command "gradle.bat" exited with code 1.
            """;

        Assert.Equal(
            "Gradle could not make the app: Could not determine the dependencies of task ':compileDebugJavaWithJavac'. Failed to install the following SDK components: platforms;android-36 Android SDK Platform 36",
            GameProject.GradleWentWrong(Printed));
        Assert.Null(GameProject.GradleWentWrong("BUILD SUCCESSFUL in 5s"));
    }

    /// <summary>
    /// A script made in the Project panel as a new one is by default, and named there, builds in a
    /// game of its own, with its warnings as errors: its component, system and plugin are named as
    /// typed, in the namespace the build says, which is the one it was written in before any build
    /// had said; and played, its system moves what carries the component up and says where it is.
    /// </summary>
    [Fact]
    public async Task AScriptMadeInTheProjectPanelBuildsAsTheComponentNamed()
    {
        string scratch = Scratch();
        try
        {
            string engine = Path.Combine(Repository(), "dotnet", "src");
            File.WriteAllText(
                Path.Combine(scratch, "Made Game.csproj"),
                $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <Nullable>enable</Nullable>
                    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="{Path.Combine(engine, "Abyss.Core", "Abyss.Core.csproj")}" />
                    <ProjectReference Include="{Path.Combine(engine, "Abyss.SourceGenerators", "Abyss.SourceGenerators.csproj")}"
                                      OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
                  </ItemGroup>
                </Project>
                """);
            string assets = Path.Combine(scratch, "assets");
            Directory.CreateDirectory(assets);
            Directory.CreateDirectory(Path.Combine(scratch, GameProject.ScriptsFolder));

            var project = new Abyss.Editor.ViewModels.ProjectViewModel
            {
                Scripts = new Abyss.Editor.ViewModels.ScriptTemplate(
                    GameProject.ScriptsFolder,
                    (space, name) => CSharpScript.Text(space, name, NewScriptKind.ComponentSystemAndPlugin))
                {
                    Namespace = () => CSharpScript.Namespace("Made Game"),
                },
            };
            project.Scan(assets, AssetDatabase.Open(assets), [GameProject.ScriptsFolder]);
            project.OpenFolder(project.Tops[1]);

            Assert.True(project.Making.NewScript()!.Done);
            project.RenameText = "Health.cs";
            Abyss.Editor.ViewModels.FileChange named = project.EndRename(true)!;

            // As the editor does with a file renamed: the component in it is renamed with it.
            string file = Path.Combine(scratch, GameProject.ScriptsFolder, "Health.cs");
            ComponentRenamePlan plan = ComponentRenames.Plan(named.From, file, File.ReadAllText(file), (_, _) => null)!;
            ComponentRenamed renamed = await ComponentRenames.Rename(scratch, plan, ComponentRenames.References(null));
            Assert.Null(renamed.Why);
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("NewScript", text, StringComparison.Ordinal);
            foreach (string expected in (string[])["[assembly: AbyssPlugin<Made_Game.HealthPlugin>]", "partial struct Health", "partial class HealthSystem", "void UpdateHealth(", "in Health health,", "health.Speed", "HealthSystem.AddUpdateHealth(", "class HealthPlugin"])
            {
                Assert.Contains(expected, text, StringComparison.Ordinal);
            }

            GameBuild built = GameProject.Find(scratch).Build();

            Assert.True(built.Built, string.Join("\n", built.Errors));
            Assert.Equal("Made_Game", built.RootNamespace);

            Assembly game = GameAssembly.Read(built.Assembly!);
            Type health = Assert.Single(GameAssembly.Components(game));
            Assert.Equal("Made_Game.Health", health.FullName);

            using World world = World.Create();
            List<string> notes = [];
            Assert.Equal(["Health"], GameAssembly.Register(game, world, notes).Select(found => found.Name));
            Assert.Empty(notes);
            ComponentLayout layout = world.LayoutOf("Health");
            Assert.Equal(FieldKind.F32, layout["Speed"].Kind);

            // Played: what carries it, two units a second for half of one, is one up, and the log says so.
            var commands = world.CreateCommandBuffer();
            SpawnBatch carrier = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
            carrier.GetSpan<Transform>(0)[0] = Transform.Identity;
            ulong entity = carrier.Entities[0];
            world.Apply(commands);
            world.AddComponent(entity, layout.Id);
            world.WriteComponent(entity, layout.Id, layout["Speed"].Offset, BitConverter.GetBytes(2f));

            LogReader reader = LogReader.FromNow();
            using var schedule = new Schedule(world);
            schedule.AddPlugins(game);
            schedule.Run(0.5f);

            Assert.Equal(0, schedule.FailureCount);
            Assert.Equal(1f, world.ReadTransform(entity)!.Value.TranslationY);
            List<LogEntry> said = [];
            reader.Read(said);
            Assert.Contains(said, entry => entry.Source == Log.Game && entry.Message == "Y = 1");
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>What the SDK prints is read into where the build went, or why it did not.</summary>
    /// <remarks>Both outputs are what the SDK printed for a real build, a good one and a broken one.</remarks>
    [Fact]
    public void WhatABuildPrintsIsReadIntoWhereItWentOrWhyNot()
    {
        const string Good = """
            {
              "Properties": {
                "TargetPath": "C:\\games\\orbit\\bin\\Debug\\net10.0\\Abyss.Orbit.dll",
                "AbyssGamePath": "C:\\games\\rust\\target\\debug\\abyss_sample_orbit.dll"
              }
            }
            """;

        GameBuild built = GameBuild.Read(0, Good, string.Empty, TimeSpan.FromSeconds(2));
        Assert.True(built.Built);
        Assert.Equal(@"C:\games\orbit\bin\Debug\net10.0\Abyss.Orbit.dll", built.Assembly);
        Assert.Equal(@"C:\games\rust\target\debug\abyss_sample_orbit.dll", built.Library);

        // A game with no Rust has no library, and the property is there and empty.
        GameBuild plain = GameBuild.Read(0, Good.Replace(@"C:\\games\\rust\\target\\debug\\abyss_sample_orbit.dll", string.Empty, StringComparison.Ordinal), string.Empty, TimeSpan.Zero);
        Assert.True(plain.Built);
        Assert.Null(plain.Library);

        const string Broken = """
            C:\games\broken\Broken.cs(1,31): error CS1525: Invalid expression term '}' [C:\games\broken\Broken.csproj]
            C:\games\broken\Broken.cs(1,31): error CS1002: ; expected [C:\games\broken\Broken.csproj]
            """;

        GameBuild failed = GameBuild.Read(1, @"C:\games\broken\bin\Debug\net10.0\Broken.dll", Broken, TimeSpan.Zero);
        Assert.False(failed.Built);
        Assert.Null(failed.Assembly);
        Assert.Equal(2, failed.Errors.Count);
        Assert.Contains("CS1525", failed.Errors[0], StringComparison.Ordinal);

        GameBuild silent = GameBuild.Read(1, string.Empty, "MSBUILD : error? something odd", TimeSpan.Zero);
        Assert.False(silent.Built);
        Assert.Contains("exit code 1", Assert.Single(silent.Errors), StringComparison.Ordinal);
    }

    /// <summary>
    /// The game's Rust is said to be building once Cargo has run for a while, once: the build's marker there that long
    /// says it, one gone sooner, as Cargo with nothing to compile is, does not, and a watch stopped says nothing.
    /// </summary>
    [Fact]
    public async Task RustBuildingIsSaidOnceCargoHasRunAWhile()
    {
        string folder = Directory.CreateTempSubdirectory("abyss-rust-building-").FullName;
        try
        {
            string marker = Path.Combine(folder, "abyss-rust-building");
            int said = 0;
            using var stop = new CancellationTokenSource();
            Task watching = GameProject.WatchRust(marker, () => Interlocked.Increment(ref said), stop.Token);

            await File.WriteAllTextAsync(marker, "cargo");
            await Task.Delay(TimeSpan.FromMilliseconds(400));
            File.Delete(marker);
            await Task.Delay(GameProject.RustSaidAfter + TimeSpan.FromMilliseconds(400));
            Assert.Equal(0, said);

            await File.WriteAllTextAsync(marker, "cargo");
            await Task.Delay(GameProject.RustSaidAfter + TimeSpan.FromMilliseconds(800));
            Assert.Equal(1, said);
            await watching.WaitAsync(TimeSpan.FromSeconds(5));

            using var stopped = new CancellationTokenSource();
            Task quiet = GameProject.WatchRust(marker, () => Interlocked.Increment(ref said), stopped.Token);
            await stopped.CancelAsync();
            await quiet.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, said);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The sample game builds, its assembly loads without holding its file, and its components are
    /// registered with everything their attributes say.
    /// </summary>
    [Fact]
    public void TheSampleGameBuildsAndItsComponentIsRegisteredAsItsAttributesSay()
    {
        GameBuild built = GameProject.Find(Sample()).Build();

        Assert.True(built.Built, string.Join(Environment.NewLine, built.Errors));
        Assert.True(File.Exists(built.Assembly), built.Assembly);
        Assert.Equal(OperatingSystem.IsWindows() ? "abyss_game_abyss_orbit" : "libabyss_game_abyss_orbit", Path.GetFileNameWithoutExtension(built.Library));
        Assert.True(File.Exists(built.Library), built.Library);

        Assembly game = GameAssembly.Read(built.Assembly!);
        Assert.Equal(["Falling", "Fox", "Glow", "Hopper", "Pilot", "Ripple", "Shimmer", "Spinner", "SwarmSpawner", "Swing", "Swirl", "Tweened", "Wobble"], GameAssembly.Components(game).Select(type => type.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["Footstep", "Slam"], GameAssembly.AnimationEvents(game).Select(type => type.Name).Order(StringComparer.Ordinal));

        // Read into memory, so the game can be rebuilt with the editor open: nothing holds the file.
        using (File.Open(built.Assembly!, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
        }

        using World world = World.Create();
        List<string> notes = [];

        Assert.Equal(
            ["Abyss.Orbit.Falling", "Abyss.Orbit.Fox", "Abyss.Orbit.Glow", "Abyss.Orbit.Hopper", "Abyss.Orbit.Pilot", "Abyss.Orbit.Ripple", "Abyss.Orbit.Shimmer", "Abyss.Orbit.Spinner", "Abyss.Orbit.SwarmSpawner", "Abyss.Orbit.Swing", "Abyss.Orbit.Swirl", "Abyss.Orbit.Tweened", "Abyss.Orbit.Wobble"],
            GameAssembly.Register(game, world, notes).Select(found => found.Name).Order(StringComparer.Ordinal));
        Assert.Empty(notes);
        Assert.Equal(["Abyss.Orbit.Footstep", "Abyss.Orbit.Slam"], world.AnimationEvents.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(world.AddableComponents(), addable => addable.Name is "Abyss.Orbit.Footstep" or "Abyss.Orbit.Slam");

        ComponentLayout wobble = world.LayoutOf("Abyss.Orbit.Wobble");
        Assert.Equal(FieldKind.F32, wobble["Height"].Kind);

        IReadOnlyList<FieldHint> hints = world.HintsOf(wobble.Id);
        FieldHint height = Assert.Single(hints, hint => hint.Field == "Height");
        Assert.Equal(new FieldRange(0, 2), height.Range);
        Assert.Equal("How far up and down it goes, in meters.", height.Tooltip);
        Assert.True(Assert.Single(hints, hint => hint.Field == "Phase").Hidden);

        // The second component, whose system gives one pyramid a material of its own.
        IReadOnlyList<FieldHint> shimmer = world.HintsOf(world.LayoutOf("Abyss.Orbit.Shimmer").Id);
        Assert.Equal(new FieldRange(0, 2), Assert.Single(shimmer, hint => hint.Field == "Speed").Range);
        Assert.True(Assert.Single(shimmer, hint => hint.Field == "Own").Hidden);
        Assert.Equal(FieldKind.U64, world.LayoutOf("Abyss.Orbit.Shimmer")["Own"].Kind);

        // And it names the plugin Play builds, which finds the component the editor registered
        // rather than registering a second one, and the editor's own, which draws for what is
        // picked and which a game on its own does not build.
        IReadOnlyList<AbyssPluginAttribute> named = AbyssPluginAttribute.In(game);
        Assert.Equal(
            ["Character3DCheck", "CharacterCheck", "InputCheck", "OrbitGame", "RippleCheck", "SoundCheck", "SwarmTest", "TweenCheck", "WobbleGizmos"],
            named.Select(plugin => plugin.Plugin.Name));
        Assert.Equal(["WobbleGizmos"], named.Where(plugin => plugin.IsEditorOnly).Select(plugin => plugin.Plugin.Name));

        using var schedule = new Schedule(world);
        schedule.AddPlugin(named.Single(plugin => plugin.Plugin.Name == "OrbitGame").Create());
        Assert.Equal(7, schedule.Count); // Wobble, Shimmer, Glow, Rain's two, Foxes and Doors; Moons is a flow

        // Every plugin but the editor's, its packages' components registered first, as the editor
        // registers them: the character checks ask for theirs.
        foreach (Assembly package in GameAssembly.PackagesOf(game, notes))
        {
            GameAssembly.Register(package, world, notes);
        }

        using var played = new Schedule(world);
        played.AddPlugins(game);
        Assert.Equal(12, played.Count); // OrbitGame's, Swarm's two, Input check, Ripple check and Hopper; the rest flows and fixed steps

        using var drawing = new Schedule(world);
        drawing.AddPlugin(named.Single(plugin => plugin.IsEditorOnly).Create());
        Assert.Equal(1, drawing.Count);
    }

    /// <summary>
    /// A game's context still loads what its game asks for after the garbage collector has run, though
    /// nothing but the game's assembly is held: a package's assembly first used as the game plays.
    /// </summary>
    [Fact]
    public void AGamesContextLoadsWhatItsGameAsksForAfterACollection()
    {
        GameBuild built = GameProject.Find(Sample()).Build();
        Assert.True(built.Built, string.Join(Environment.NewLine, built.Errors));
        Assembly game = GameAssembly.Read(built.Assembly!);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        AssemblyLoadContext context = Assert.IsAssignableFrom<AssemblyLoadContext>(AssemblyLoadContext.GetLoadContext(game));
        Assembly physics = context.LoadFromAssemblyName(new AssemblyName("Abyss.Physics3D"));
        Assert.Same(context, AssemblyLoadContext.GetLoadContext(physics));
        context.Unload();
    }

    /// <summary>
    /// The sample's <c>Shimmer</c>, played on its own scene, gives Pyramid 2 a copy of the material
    /// every pyramid shares and changes only the copy - and its first frame, before the model's
    /// file has arrived, fails nothing; and its <c>Glow</c> draws Pyramid 3 with the game's own shader.
    /// </summary>
    [Fact]
    public void TheSampleGivesOnePyramidAMaterialOfItsOwn()
    {
        GameBuild built = GameProject.Find(Sample()).Build();
        Assert.True(built.Built, string.Join(Environment.NewLine, built.Errors));
        Assembly game = GameAssembly.Read(built.Assembly!);

        string assets = Path.Combine(Sample(), "assets");
        string scratch = Scratch();
        try
        {
            using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });

            // Its packages' too, as the editor registers them: the sample's scripts ask for theirs.
            GameAssembly.RegisterAll(game, GameAssembly.PackagesOf(game, []), world, []);

            // And the pyramid drawn from its import, as the editor imports it.
            string artifact = Path.Combine(scratch, "pyramid" + ModelImporter.Extension);
            ModelImporter.Import(Path.Combine(assets, "models", "pyramid.gltf"), ImportSettings.NothingSaid, artifact);
            ModelImporter.Use(world, "models/pyramid.gltf", artifact);

            var database = AssetDatabase.Open(assets);
            Abyss.Core.Scenes.SceneLoad loaded = Abyss.Core.Scenes.SceneFile.Open(
                world,
                Path.Combine(assets, "scenes", "orbit.scene"),
                database,
                new Abyss.Core.Scenes.PrefabFolder(database));
            ulong odd = loaded.Named["Pyramid 2"];
            ulong other = loaded.Named["Pyramid 4"];
            MaterialId shared = world.MaterialOf(other)!.Value;

            using var played = new Schedule(world);
            played.AddPlugins(game);

            played.Run(1f / 60f);
            world.Tick();
            Assert.Equal(0, played.FailureCount);
            MaterialId own = world.MaterialOf(odd)!.Value;
            Assert.NotEqual(shared, own);

            // The material is the scene's own, made as it opened; what arrives is the model's texture.
            var texture = new ImageId(world.SpecOf(shared).BaseColorTexture);
            for (int frame = 0; frame < 500 && world.StateOf(texture) != AssetState.Loaded; frame++)
            {
                world.RunBevyFrame();
                world.Tick();
                Thread.Sleep(2);
            }

            Assert.Equal(AssetState.Loaded, world.StateOf(texture));
            played.Run(0.5f);
            world.Tick();

            Assert.Equal(0, played.FailureCount);
            Assert.Equal(own, world.MaterialOf(odd));
            Assert.Equal(shared, world.MaterialOf(other));
            Assert.Equal(shared, world.MaterialOf(loaded.Named["Middle"]));

            MaterialSpec theirs = world.SpecOf(shared);
            MaterialSpec mine = world.SpecOf(own);
            Assert.False(mine.Matches(theirs), "only the copy changed color");
            Assert.Equal(theirs.BaseColorTexture, mine.BaseColorTexture);
            Assert.Equal(theirs.PerceptualRoughness, mine.PerceptualRoughness);

            // And Pyramid 3 is drawn with the game's own shader, out of its shaders folder, its speed the
            // component's rather than the 2 the shader starts it at.
            MaterialId glowing = world.MaterialOf(loaded.Named["Pyramid 3"])!.Value;
            ShaderId glow = world.ShaderOf(glowing)!.Value;
            Assert.Equal("glow.wesl", world.PathOf(glow));
            Assert.Equal(3f, world.GetFloat(glowing, "speed"));
            Assert.Equal(["color", "glow_color", "speed", "roughness"], world.LayoutOf(glow).Values.Select(value => value.Name));

            // The script let go of the copy as it gave it, so it goes when the pyramid does; the scene's
            // own, made rather than loaded, stays.
            CommandBuffer commands = world.CreateCommandBuffer();
            commands.Despawn(odd);
            world.Apply(commands);
            world.Tick();
            Assert.Equal(AssetState.Unloaded, world.StateOf(own));
            Assert.Equal(AssetState.NotLoaded, world.StateOf(shared));
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>
    /// A project file that sets <c>AbyssForceSerializeAllFields</c> is read, from a real build, as
    /// saying every field of its scenes is written.
    /// </summary>
    [Fact]
    public void AProjectThatForcesEveryFieldIsBuiltAndReadAsSayingSo()
    {
        string scratch = Scratch();
        try
        {
            File.WriteAllText(
                Path.Combine(scratch, "Forced.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <AbyssForceSerializeAllFields>true</AbyssForceSerializeAllFields>
                  </PropertyGroup>
                </Project>
                """);
            File.WriteAllText(Path.Combine(scratch, "Forced.cs"), "public class Forced { }\n");

            GameBuild built = GameProject.Find(scratch).Build();

            Assert.True(built.Built, string.Join("\n", built.Errors));
            Assert.True(built.Writing.ForceSerializeAllFields);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>A game that does not build says what the compiler said.</summary>
    [Fact]
    public void AGameThatDoesNotBuildSaysWhatTheCompilerSaid()
    {
        string scratch = Scratch();
        try
        {
            File.WriteAllText(
                Path.Combine(scratch, "Broken.csproj"),
                """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
            File.WriteAllText(Path.Combine(scratch, "Broken.cs"), "public class Broken { int x = }\n");

            GameBuild built = GameProject.Find(scratch).Build();

            Assert.False(built.Built);
            Assert.Contains(built.Errors, error => error.Contains("error CS1525", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>
    /// A game's library is loaded from a copy, kept while it is the same file and replaced when
    /// the game builds a new one.
    /// </summary>
    [Fact]
    public void AGamesLibraryIsLoadedFromACopyThatFollowsItsBuilds()
    {
        string scratch = Scratch();
        string name = "abyss-test-" + Guid.NewGuid().ToString("N");
        string games = Path.Combine(Path.GetTempPath(), "abyss-editor", name);

        try
        {
            string library = Path.Combine(scratch, "game.dll");
            File.WriteAllBytes(library, [1, 2, 3]);

            string first = GameLibrary.Stage(name, library);
            Assert.Equal([1, 2, 3], File.ReadAllBytes(first));
            Assert.Equal(first, GameLibrary.Stage(name, library));

            File.WriteAllBytes(library, [1, 2, 3, 4]);
            File.SetLastWriteTimeUtc(library, DateTime.UtcNow.AddMinutes(1));

            string second = GameLibrary.Stage(name, library);
            Assert.NotEqual(first, second);
            Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(second));
            Assert.False(File.Exists(first), "the copy of a build that is gone is cleared");
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
            if (Directory.Exists(games))
            {
                Directory.Delete(games, recursive: true);
            }
        }
    }

    /// <summary>
    /// A rebuilt game is loaded in place of the one that was: its component registered again with
    /// every value moved across, and the assembly it replaced unloaded once nothing holds it.
    /// </summary>
    [Fact]
    public void ARebuiltGameIsLoadedInPlaceOfTheOneThatWas()
    {
        GameProject game = GameProject.Find(Sample());
        GameBuild built = game.Build();
        Assert.True(built.Built, string.Join(Environment.NewLine, built.Errors));

        using World world = World.Create();
        List<string> notes = [];
        using GameScripts scripts = GameScripts.Open(game, built, built.Library, world, notes);
        Assert.Empty(notes);

        ComponentId first = scripts.Components.Single(component => component.Name == "Abyss.Orbit.Wobble").Id;
        ComponentLayout wobble = world.LayoutOf(first)!;
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        Assert.True(world.AddComponent(entity, first));
        world.WriteComponent(entity, first, wobble["Height"].Offset, BitConverter.GetBytes(0.5f));

        WeakReference old = LoadContextOf(scripts);

        GameReload reloaded = scripts.Reload(world, built);

        Assert.True(reloaded.Loaded);
        Assert.False(reloaded.RustChanged, "the same build's library is the one the engine runs");
        Assert.Empty(reloaded.Notes);
        Assert.Empty(reloaded.Kept);

        ComponentId second = scripts.Components.Single(component => component.Name == "Abyss.Orbit.Wobble").Id;
        Assert.NotEqual(first, second);
        Assert.Contains(reloaded.Moves, move => move.From == first);
        Assert.DoesNotContain(first, world.ComponentsOf(entity));

        var bytes = new byte[world.SizeOf(second)!.Value];
        world.ReadComponent(entity, second, bytes);
        Assert.Equal(0.5f, BitConverter.ToSingle(bytes, world.LayoutOf(second)!["Height"].Offset));

        for (int attempt = 0; attempt < 10 && old.IsAlive; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(old.IsAlive, "the build it replaced is unloaded");
    }

    /// <summary>
    /// A game played again is loaded again, the same build afresh, so its statics start as a game on
    /// its own starts them: its types found under the components and resources the last load's
    /// registered, nothing registered again and no value moved; a service of a type of the last
    /// load's taken away; and the last load unloaded once nothing holds it.
    /// </summary>
    [Fact]
    public void AGamePlayedAgainIsLoadedAgainUnderItsRegistrations()
    {
        GameProject game = GameProject.Find(Sample());
        GameBuild built = game.Build();
        Assert.True(built.Built, string.Join(Environment.NewLine, built.Errors));

        using World world = World.Create();
        List<string> notes = [];
        using GameScripts scripts = GameScripts.Open(game, built, built.Library, world, notes);
        Assert.Empty(notes);

        ComponentId wobble = scripts.Components.Single(component => component.Name == "Abyss.Orbit.Wobble").Id;
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        Assert.True(world.AddComponent(entity, wobble));
        world.WriteComponent(entity, wobble, world.LayoutOf(wobble)!["Height"].Offset, BitConverter.GetBytes(0.5f));

        (ResourceId resource, Guid build) = Played(world, scripts);
        int services = world.Services.Count;
        int components = scripts.Components.Count;

        WeakReference old = LoadContextOf(scripts);

        Assert.True(scripts.LoadAgain(world, notes));
        Assert.Empty(notes);

        Assembly second = scripts.Code!;
        Assert.False(IsIn(old, second), "a load of its own");
        Assert.Equal(build, second.ManifestModule.ModuleVersionId);
        Assert.Equal(components, scripts.Components.Count);

        Type twin = second.GetType("Abyss.Orbit.Wobble")!;
        object found = Generic(nameof(World.Component), 0).MakeGenericMethod(twin).Invoke(world, [])!;
        Assert.Equal(wobble, (ComponentId)found.GetType().GetProperty("Id")!.GetValue(found)!);
        Assert.Equal(resource, ResourceOf(world, twin, register: false));
        Assert.Equal(services - 1, world.Services.Count);

        Assert.Contains(wobble, world.ComponentsOf(entity));
        var bytes = new byte[world.SizeOf(wobble)!.Value];
        world.ReadComponent(entity, wobble, bytes);
        Assert.Equal(0.5f, BitConverter.ToSingle(bytes, world.LayoutOf(wobble)!["Height"].Offset));

        for (int attempt = 0; attempt < 10 && old.IsAlive; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(old.IsAlive, "the load before is unloaded");
    }

    // What a play leaves of a load of the game's: a resource of its struct, and a service of its
    // class; and which build it is. From a frame that is gone once this returns, so nothing of the
    // load is held by the test's own.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (ResourceId Resource, Guid Build) Played(World world, GameScripts scripts)
    {
        Assembly code = scripts.Code!;
        ResourceId resource = ResourceOf(world, code.GetType("Abyss.Orbit.Wobble")!, register: true);
        Type plugin = code.GetType("Abyss.Orbit.OrbitGame")!;
        typeof(Services).GetMethod(nameof(Services.Add))!.MakeGenericMethod(plugin).Invoke(world.Services, [Activator.CreateInstance(plugin)]);
        return (resource, code.ManifestModule.ModuleVersionId);
    }

    // Whether an assembly is in the load context held weakly, from a frame of its own for the same reason.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsIn(WeakReference context, Assembly assembly) =>
        ReferenceEquals(context.Target, AssemblyLoadContext.GetLoadContext(assembly));

    // The resource a game's struct is registered as, registered first where asked, by reflection,
    // as nothing here can name the game's type.
    private static ResourceId ResourceOf(World world, Type type, bool register)
    {
        object made = Generic(register ? nameof(World.RegisterResource) : nameof(World.Resource), 1).MakeGenericMethod(type).Invoke(world, [null])!;
        return (ResourceId)made.GetType().GetProperty("Id")!.GetValue(made)!;
    }

    // The world's generic method of a name taking so many arguments.
    private static MethodInfo Generic(string name, int arguments) =>
        typeof(World).GetMethods().Single(method => method.Name == name && method.IsGenericMethodDefinition && method.GetParameters().Length == arguments);

    /// <summary>
    /// A change to a game's C# marks its scripts stale, and what a build writes does not.
    /// </summary>
    [Fact]
    public void AChangeToAGamesScriptsMarksThemStale()
    {
        string scratch = Scratch();
        try
        {
            File.WriteAllText(
                Path.Combine(scratch, "Stale.csproj"),
                """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");

            using World world = World.Create();
            using GameScripts scripts = GameScripts.Open(GameProject.Find(scratch), null, null, world, []);

            Directory.CreateDirectory(Path.Combine(scratch, "obj"));
            File.WriteAllText(Path.Combine(scratch, "obj", "Generated.cs"), "// written by a build\n");
            Thread.Sleep(1000);
            Assert.False(scripts.Stale, "what a build writes is not a change to the scripts");

            File.WriteAllText(Path.Combine(scratch, "Game.cs"), "public class Game { }\n");
            for (int waited = 0; waited < 50 && !scripts.Stale; waited++)
            {
                Thread.Sleep(100);
            }

            Assert.True(scripts.Stale);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>
    /// A write the build had already read, reported by the watcher once the build has started, is
    /// no change; one made after it started is, and so is a file made since, or deleted.
    /// </summary>
    /// <remarks>
    /// What the watcher says is said here by hand, so the test does not depend on when the watcher
    /// gets round to it: the editor's rename of a component writes its files and builds at once,
    /// and a report of those writes arriving after the build began made the next return to the
    /// editor build again.
    /// </remarks>
    [Fact]
    public void AWriteTheBuildReadIsNoChange()
    {
        string scratch = Scratch();
        try
        {
            File.WriteAllText(
                Path.Combine(scratch, "Stale.csproj"),
                """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");

            // The package below made before the watcher starts, which would hear its folder come
            // whenever it got round to it, and that is a change.
            Directory.CreateDirectory(Path.Combine(scratch, GamePackages.FolderName, "acme.demo"));

            using World world = World.Create();
            using GameScripts scripts = GameScripts.Open(GameProject.Find(scratch), null, null, world, []);
            string game = Path.Combine(scratch, "scripts", "Game.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(game)!);

            File.WriteAllText(game, "public class Game { }\n");
            scripts.Begin();
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, game));
            scripts.Touched(null, Said(WatcherChangeTypes.Created, game));
            Assert.False(scripts.Stale, "a write the build read is no change");

            File.WriteAllText(game, "public class Game { public int Score; }\n");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, game));
            Assert.True(scripts.Stale, "a write after the build started is a change");

            scripts.Begin();
            string other = Path.Combine(scratch, "scripts", "Other.cs");
            File.WriteAllText(other, "public class Other { }\n");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, other));
            Assert.True(scripts.Stale, "a file made since is a change");

            scripts.Begin();
            File.Delete(other);
            scripts.Touched(null, Said(WatcherChangeTypes.Deleted, other));
            Assert.True(scripts.Stale, "a file deleted is a change");

            // As the build found it, but renamed: a rename always is.
            scripts.Begin();
            scripts.Touched(null, new RenamedEventArgs(WatcherChangeTypes.Renamed, Path.GetDirectoryName(game)!, "Game.cs", "Old.cs"));
            Assert.True(scripts.Stale, "a file renamed is a change");

            // The input actions and the layers, which the build names in the game's code; no other
            // settings file.
            scripts.Begin();
            string settings = Path.Combine(scratch, "settings", "audio.json");
            Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
            File.WriteAllText(settings, "{}");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, settings));
            Assert.False(scripts.Stale, "the mix is no script");
            string input = InputActions.FileIn(scratch);
            File.WriteAllText(input, "{}");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, input));
            Assert.True(scripts.Stale, "the input actions are named in the code");
            scripts.Begin();
            string layers = LayerSettings.FileIn(scratch);
            File.WriteAllText(layers, "{}");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, layers));
            Assert.True(scripts.Stale, "and so are the layers");

            // And a UI document, and the identity its sidecar gives it, half of whose class the
            // build writes; not another asset's sidecar.
            scripts.Begin();
            string picture = Path.Combine(scratch, "assets", "ui", "logo.png.abyss");
            Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
            File.WriteAllText(picture, "{}");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, picture));
            Assert.False(scripts.Stale, "an image's sidecar is no script");
            string menu = Path.Combine(scratch, "assets", "ui", "menu.ui");
            File.WriteAllText(menu, "{}");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, menu));
            Assert.True(scripts.Stale, "a UI document's elements are named in the code");
            scripts.Begin();
            File.WriteAllText(menu + ".abyss", "{}");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, menu + ".abyss"));
            Assert.True(scripts.Stale, "and its identity registers its class");

            // A string table's entries' names and identities, which its keys are; not its texts. And
            // its sidecar, which gives the keys their table: one made after a build is a change.
            string strings = Path.Combine(scratch, "assets", "localization", "menu.strings");
            Directory.CreateDirectory(Path.GetDirectoryName(strings)!);
            File.WriteAllText(strings, """{ "abyssStrings": 1, "nextId": 2, "entries": { "Play": { "id": 1, "text": { "en": "Play" } } } }""");
            scripts.Begin();
            File.WriteAllText(strings, """{ "abyssStrings": 1, "nextId": 2, "entries": { "Play": { "id": 1, "text": { "en": "Play", "ru": "Играть" } } } }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, strings));
            Assert.False(scripts.Stale, "a translation typed is no key");
            File.WriteAllText(strings, """{ "abyssStrings": 1, "nextId": 3, "entries": { "Play": { "id": 1, "text": { "en": "Play" } }, "Quit": { "id": 2, "text": {} } } }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, strings));
            Assert.True(scripts.Stale, "an entry added is a key");
            scripts.Begin();
            File.WriteAllText(strings + ".abyss", """{ "version": 1, "guid": "99999999999999999999999999999999" }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, strings + ".abyss"));
            Assert.True(scripts.Stale, "the table's identity, made after the build, is its keys'");
            scripts.Begin();
            File.WriteAllText(strings + ".abyss", """{ "version": 1, "guid": "99999999999999999999999999999999", "labels": ["menus"] }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, strings + ".abyss"));
            Assert.False(scripts.Stale, "and nothing else in its sidecar is");

            // A table read half written says nothing until it is whole; one a build found so builds
            // again once it can be read.
            string whole = File.ReadAllText(strings);
            File.WriteAllText(strings, whole[..(whole.Length / 2)]);
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, strings));
            Assert.False(scripts.Stale, "a table half written is no change yet");
            scripts.Begin();
            File.WriteAllText(strings, whole);
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, strings));
            Assert.True(scripts.Stale, "one a build found half written builds once it is whole");

            // A package's manifest, which its project is written from; not a file of that name elsewhere.
            scripts.Begin();
            string elsewhere = Path.Combine(scratch, "assets", PackageManifest.FileName);
            File.WriteAllText(elsewhere, "{}");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, elsewhere));
            Assert.False(scripts.Stale, "a package.json in the assets is no package's");
            string manifest = Path.Combine(scratch, GamePackages.FolderName, "acme.demo", PackageManifest.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);
            File.WriteAllText(manifest, "{}");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, manifest));
            Assert.True(scripts.Stale, "a package's namespace and needs are its project's");

            // And a package's folder come or gone whole, which is all the platform says of one
            // moved in by Install or out by Remove; not a folder of the assets.
            string trees = Path.Combine(scratch, GamePackages.FolderName, "acme.trees");
            scripts.Begin();
            scripts.Touched(null, Said(WatcherChangeTypes.Created, trees));
            Assert.True(scripts.Stale, "a package installed is code to build");
            scripts.Begin();
            scripts.Touched(null, Said(WatcherChangeTypes.Deleted, trees));
            Assert.True(scripts.Stale, "and one removed is code gone");
            scripts.Begin();
            scripts.Touched(null, Said(WatcherChangeTypes.Created, Path.Combine(scratch, "assets", "trees")));
            Assert.False(scripts.Stale, "a folder of the assets is no package");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, Path.GetDirectoryName(manifest)!));
            Assert.False(scripts.Stale, "a package's folder written to is a file come or gone in it, said of the file");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, Path.Combine(Path.GetDirectoryName(manifest)!, "Acme.Demo.csproj")));
            Assert.False(scripts.Stale, "a package's project is the build's, written from its manifest");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, Path.Combine(Path.GetDirectoryName(manifest)!, "scripts", "Tools.csproj")));
            Assert.True(scripts.Stale, "one deeper in it is no project the build writes");

            // A sidecar changed in what the keys are written from - ticked Addressable, unticked,
            // a model's meshes named - and not in how its file is imported.
            string door = Path.Combine(scratch, "assets", "models", "door.gltf.abyss");
            Directory.CreateDirectory(Path.GetDirectoryName(door)!);
            File.WriteAllText(door, """{ "version": 1, "guid": "3084d1ecb0014ab4ab11b19318e7eda1" }""");
            scripts.Begin();
            File.WriteAllText(door, """{ "version": 1, "guid": "3084d1ecb0014ab4ab11b19318e7eda1", "address": "door" }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, door));
            Assert.True(scripts.Stale, "ticked Addressable, it has a key");
            scripts.Begin();
            File.WriteAllText(door, """{ "version": 1, "guid": "3084d1ecb0014ab4ab11b19318e7eda1", "import": { "scale": 2 }, "address": "door" }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, door));
            Assert.False(scripts.Stale, "how it is imported is no key's");
            File.WriteAllText(door, """{ "version": 1, "guid": "3084d1ecb0014ab4ab11b19318e7eda1", "meshes": [{ "label": "Mesh0/Primitive0" }], "address": "door" }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, door));
            Assert.True(scripts.Stale, "its meshes named, they have keys");
            scripts.Begin();
            File.WriteAllText(door, """{ "version": 1, "guid": "3084d1ecb0014ab4ab11b19318e7eda1", "meshes": [{ "label": "Mesh0/Primitive0" }] }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Changed, door));
            Assert.True(scripts.Stale, "unticked, its keys are gone");
            scripts.Begin();
            File.Delete(door);
            scripts.Touched(null, Said(WatcherChangeTypes.Deleted, door));
            Assert.False(scripts.Stale, "a file with no key gone takes none with it");
            File.WriteAllText(door, """{ "version": 1, "guid": "3084d1ecb0014ab4ab11b19318e7eda1", "address": "door" }""");
            scripts.Begin();
            File.Move(door, door + ".bak");
            scripts.Touched(null, new RenamedEventArgs(WatcherChangeTypes.Renamed, Path.GetDirectoryName(door)!, "door.gltf.abyss.bak", "door.gltf.abyss"));
            Assert.True(scripts.Stale, "a sidecar renamed away takes its key with it");

            // A file made inside a folder ticked Addressable has a key through it; a shader always has one, a package's too.
            string enemies = Path.Combine(scratch, "assets", "enemies");
            Directory.CreateDirectory(enemies);
            File.WriteAllText(enemies + ".abyss", """{ "version": 1, "guid": "44444444444444444444444444444444", "address": "foes" }""");
            scripts.Begin();
            string goblin = Path.Combine(enemies, "goblin.prefab.abyss");
            File.WriteAllText(goblin, """{ "version": 1, "guid": "55555555555555555555555555555555" }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, goblin));
            Assert.True(scripts.Stale, "a file in an addressable folder has a key");
            scripts.Begin();
            string glow = Path.Combine(scratch, "shaders", "glow.wesl.abyss");
            Directory.CreateDirectory(Path.GetDirectoryName(glow)!);
            File.WriteAllText(glow, """{ "version": 1, "guid": "66666666666666666666666666666666" }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, glow));
            Assert.True(scripts.Stale, "every shader has a key");
            scripts.Begin();
            string noise = Path.Combine(scratch, GamePackages.FolderName, "acme.demo", "shaders", "noise.wgsl.abyss");
            Directory.CreateDirectory(Path.GetDirectoryName(noise)!);
            File.WriteAllText(noise, """{ "version": 1, "guid": "77777777777777777777777777777777" }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, noise));
            Assert.True(scripts.Stale, "and every package's shader");
            scripts.Begin();
            string cached = Path.Combine(scratch, "cache", "models", "door.gltf.abyss");
            Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
            File.WriteAllText(cached, """{ "version": 1, "guid": "88888888888888888888888888888888", "address": "elsewhere" }""");
            scripts.Touched(null, Said(WatcherChangeTypes.Created, cached));
            Assert.False(scripts.Stale, "a sidecar outside the assets and shaders is no key's");

            foreach ((string[] path, bool built, string why) in new (string[], bool, string)[]
            {
                (["rust", "src", "lib.rs"], true, "the game's Rust is built into its library"),
                (["rust", "Cargo.toml"], true, "and so is what its crate's manifest says"),
                ([GamePackages.FolderName, "acme.demo", "rust", "src", "lib.rs"], true, "and a package's Rust"),
                (["Cargo.toml"], false, "the workspace is the build's, written each time it builds"),
                (["Cargo.lock"], false, "and its lock cargo's"),
                (["obj", "abyss", "rust", "lib.rs"], false, "and the library's crate the build's"),
                (["assets", "notes.rs"], false, "a file of Rust elsewhere is nobody's crate"),
                ([GamePackages.FolderName, "acme.demo", "scripts", "rust", "lib.rs"], false, "nor one in a package's other folders"),
            })
            {
                scripts.Begin();
                string file = Path.Combine([scratch, .. path]);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "// written");
                scripts.Touched(null, Said(WatcherChangeTypes.Changed, file));
                Assert.True(scripts.Stale == built, why);
            }
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>What the watcher would say of a file.</summary>
    private static FileSystemEventArgs Said(WatcherChangeTypes change, string path) =>
        new(change, Path.GetDirectoryName(path)!, Path.GetFileName(path));

    /// <summary>
    /// A built game's notices are what Cargo links into its player, asked for real of the crate a
    /// build writes, with the sample's library's crate as the game's: the .NET runtime first; the
    /// engine's crates with the repository's licenses; Bevy's with their own; and not the player's
    /// crate, the game's two, a procedural macro, what only another platform links, or what only the
    /// editor does - the importers' readers and encoders, the trash - which the player is built
    /// without; nor the crates of an engine module the player is built without.
    /// </summary>
    [Fact]
    public void AGameCarriesWhatCargoLinksIntoItsPlayer()
    {
        string scratch = Scratch();
        try
        {
            string repository = Repository();
            File.WriteAllText(Path.Combine(scratch, "Noted.csproj"), "<Project />");
            string crate = Path.Combine(scratch, "obj", "player");
            Directory.CreateDirectory(crate);
            string templates = Path.Combine(repository, "dotnet", "build", "player");
            string player = Path.Combine(repository, "rust", "crates", "abyss-player");
            // The sample's library's crate, as its build writes it, with the sample's own crate in it.
            GameBuild sample = GameProject.Find(Sample()).Build();
            Assert.True(sample.Built, string.Join(Environment.NewLine, sample.Errors));
            string library = Path.Combine(Sample(), "obj", "abyss", "rust").Replace(Path.DirectorySeparatorChar, '/');
            void Write(string modules) => File.WriteAllText(
                Path.Combine(crate, "Cargo.toml"),
                File.ReadAllText(Path.Combine(templates, "Cargo.toml.in"))
                    .Replace("@ABYSS_PLAYER@", player, StringComparison.Ordinal)
                    .Replace("@ABYSS_OPT_LEVEL@", "3", StringComparison.Ordinal)
                    .Replace(
                        "features = [@ABYSS_MODULES@] }",
                        $"features = [{modules}] }}\ngame = {{ path = '{library}', package = \"abyss-game-abyss-orbit\", optional = true }}",
                        StringComparison.Ordinal)
                + "\n[features]\ngame = [\"dep:game\"]\n");
            Write("\"audio\", \"gamepads\"");
            File.Copy(Path.Combine(templates, "main.rs"), Path.Combine(crate, "main.rs"));
            File.Copy(Path.Combine(repository, "rust", "Cargo.lock"), Path.Combine(crate, "Cargo.lock"));

            IReadOnlyList<ThirdPartyNotice> notices = GameProject.Find(scratch).Notices();

            Assert.Equal((".NET runtime", "MIT"), (notices[0].Name, notices[0].License));
            Assert.NotEmpty(notices[0].Texts);
            ThirdPartyNotice engine = notices.Single(notice => notice.Name == "abyss-player");
            Assert.Equal([File.ReadAllText(Path.Combine(repository, "LICENSE-APACHE")), File.ReadAllText(Path.Combine(repository, "LICENSE-MIT"))], engine.Texts);
            Assert.Contains(notices, notice => notice.Name == "abyss-core");
            ThirdPartyNotice bevy = notices.Single(notice => notice.Name == "bevy_ecs");
            Assert.Equal("MIT OR Apache-2.0", bevy.License);
            Assert.NotEmpty(bevy.Texts);
            Assert.DoesNotContain(notices, notice => notice.Name is "abyss-game" or "abyss-game-abyss-orbit" or "abyss-sample-orbit" or "bevy_ecs_macros" or "bevy_reflect_derive" or "ndk");

            // A Mac's player opens its window, draws through Metal and plays its sound through objc2, which a player for
            // Windows or Linux links none of.
            Assert.Equal(OperatingSystem.IsMacOS(), notices.Any(notice => notice.Name == "objc2"));
            Assert.DoesNotContain(notices, notice => notice.Name is "abyss-macros" or "ufbx" or "gltf" or "intel_tex_2" or "vorbis_rs" or "rubato" or "trash" or "zune-jpeg");
            Assert.Contains(notices, notice => notice.Name == "png");
            Assert.True(notices.Count > 100, $"{notices.Count} crates");
            Assert.Contains(notices, notice => notice.Name is "kira" or "symphonia");

            // A player built without the engine's sound carries none of what plays it.
            Write("\"gamepads\"");
            Assert.DoesNotContain(GameProject.Find(scratch).Notices(), notice => notice.Name is "kira" or "symphonia");
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    /// <summary>The load context a game's assembly is in, held weakly, from a frame that is gone once this returns.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference LoadContextOf(GameScripts scripts) =>
        new(AssemblyLoadContext.GetLoadContext(scripts.Code!));
}
