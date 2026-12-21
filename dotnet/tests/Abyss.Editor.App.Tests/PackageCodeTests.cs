using System.Diagnostics;
using System.Reflection;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A game's packages' C#, each built into an assembly of its own by the project the engine writes
/// for it (<c>dotnet/build/Abyss.Packages.targets</c>), and loaded into the editor beside the game's:
/// built for real by the SDK, as the editor builds a game.
/// </summary>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class PackageCodeTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-packages-" + Guid.NewGuid().ToString("N"));

    public PackageCodeTests()
    {
        string engine = Path.Combine(Repository(), "dotnet");
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, GameProject.ScriptsFolder));
        File.WriteAllText(
            Path.Combine(_game, "Made Game.csproj"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <RootNamespace>Made.Game</RootNamespace>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{Path.Combine(engine, "src", "Abyss.Core", "Abyss.Core.csproj")}" />
                <ProjectReference Include="{Path.Combine(engine, "src", "Abyss.SourceGenerators", "Abyss.SourceGenerators.csproj")}"
                                  OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
              </ItemGroup>
              <Import Project="{Path.Combine(engine, "build", "Abyss.Game.targets")}" />
            </Project>
            """);
        File.WriteAllText(Path.Combine(_game, GameProject.ScriptsFolder, "Program.cs"), """
            using System.Runtime.InteropServices;
            using Abyss.Core;
            using Made.Game;

            [assembly: AbyssPlugin<Gaming>]

            namespace Made.Game;

            /// <summary>The game's own component.</summary>
            [AbyssComponent]
            [StructLayout(LayoutKind.Sequential)]
            public partial struct Health
            {
                /// <summary>How much.</summary>
                public float Value;
            }

            /// <summary>The game's settings that are a class: a page of Project Settings, checked by its rules.</summary>
            [ProjectSettings("Shop")]
            public sealed partial class ShopSettings
            {
                /// <summary>What it sells.</summary>
                public System.Collections.Generic.List<string> Items { get; set; } = [];
            }

            /// <summary>What the shop's attributes cannot say.</summary>
            public sealed class ShopRules : SettingsRules<ShopSettings>
            {
                /// <inheritdoc/>
                public override void Check(ShopSettings settings, SettingsProblems problems)
                {
                    if (settings.Items.Count == 0)
                    {
                        problems.Add("The shop sells nothing.");
                    }
                }
            }

            /// <summary>The game's plugin, built after its packages'.</summary>
            public sealed class Gaming : IPlugin
            {
                /// <inheritdoc/>
                public void Build(Schedule schedule) => schedule.World.Services.Get<System.Collections.Generic.List<string>>().Add("game");
            }

            /// <summary>Starts it.</summary>
            public static class Program
            {
                /// <summary>What the game exits with.</summary>
                [System.STAThread]
                public static int Main(string[] args) => AbyssGame.Run(args) + (int)Acme.Demo.Spin.Heaviest;
            }
            """);

        // acme.demo needs acme.zest, whose namespace it names, and acme.yolk: so the two needed are
        // built, registered and played first, the second as well as the first, which their ids alone
        // would put last.
        Package("acme.demo", """ "dependencies": { "acme.zest": "^1.0", "acme.yolk": "^1.0" } """, "Spin.cs", """
            using System.Runtime.InteropServices;
            using Abyss.Core;
            using Acme.Demo;

            [assembly: AbyssPlugin<Demoing>]

            namespace Acme.Demo;

            /// <summary>Its plugin.</summary>
            public sealed class Demoing : IPlugin
            {
                /// <inheritdoc/>
                public void Build(Schedule schedule) => schedule.World.Services.Get<System.Collections.Generic.List<string>>().Add("demo");
            }

            /// <summary>The demo package's component.</summary>
            [AbyssComponent]
            [StructLayout(LayoutKind.Sequential)]
            public partial struct Spin
            {
                /// <summary>How fast.</summary>
                public float Speed;

                /// <summary>What the package it needs says.</summary>
                public static float Heaviest => Acme.Zesty.Zest.Most;
            }
            """);
        Package("acme.zest", """ "namespace": "Acme.Zesty" """, "Zest.cs", """
            using System.Runtime.InteropServices;
            using Abyss.Core;
            using Acme.Zesty;

            [assembly: AbyssPlugin<Zesting>]

            namespace Acme.Zesty;

            /// <summary>The package another needs.</summary>
            [AbyssComponent]
            [StructLayout(LayoutKind.Sequential)]
            public partial struct Zest
            {
                /// <summary>How much.</summary>
                public float Amount;

                /// <summary>The most there is.</summary>
                public static float Most => 0f;
            }

            /// <summary>Its plugin.</summary>
            public sealed class Zesting : IPlugin
            {
                /// <inheritdoc/>
                public void Build(Schedule schedule) => schedule.World.Services.Get<System.Collections.Generic.List<string>>().Add("zest");
            }
            """);
        Package("acme.yolk", """ "namespace": "Acme.Yolk" """, "Yolk.cs", """
            using Abyss.Core;
            using Acme.Yolk;

            [assembly: AbyssPlugin<Yolking>]

            namespace Acme.Yolk;

            /// <summary>The second package another needs.</summary>
            public sealed class Yolking : IPlugin
            {
                /// <inheritdoc/>
                public void Build(Schedule schedule) => schedule.World.Services.Get<System.Collections.Generic.List<string>>().Add("yolk");
            }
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
    /// Each package's C# is built by a project the engine writes into the game's obj from its
    /// manifest - its namespace, its own or its id's, and the packages it needs - into an assembly
    /// of its own beside the game's, and the game's .slnx lists every project. Loaded as the editor
    /// loads a game, the packages come as the game names them, each after the packages it needs,
    /// their components registered in full before the game's and their plugins found; and nothing
    /// of the build is held open, so it can be built again.
    /// </summary>
    [Fact]
    public void APackagesCodeIsAnAssemblyOfItsOwnRegisteredBeforeTheGames()
    {
        // Projects written into the package's folder named by the id and by a namespace since
        // changed; and one a person wrote, which is theirs.
        string demos = Path.Combine(_game, "packages", "acme.demo");
        string leftBy = Path.Combine(_game, "obj", "packages", "acme.demo");
        File.WriteAllText(Path.Combine(demos, "acme.demo.csproj"), "<!-- The C# of the package acme.demo, as a project of its own: written by the engine from the -->");
        File.WriteAllText(Path.Combine(demos, "Acme.Older.csproj"), "<!-- The C# of the package acme.demo, as a project of its own: written by the engine from the -->");
        File.WriteAllText(Path.Combine(demos, "Mine.csproj"), "<Project />");

        GameBuild built = GameProject.Find(_game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));

        // Each in its package's folder named as its namespace is, beside nothing of its build.
        Assert.Equal(["Acme.Demo.csproj", "Mine.csproj"], Directory.GetFiles(demos, "*.csproj").Select(Path.GetFileName).Order(StringComparer.Ordinal));
        File.Delete(Path.Combine(demos, "Mine.csproj"));
        Assert.False(Directory.Exists(Path.Combine(demos, "obj")) || Directory.Exists(Path.Combine(demos, "bin")), "what building it leaves is in the game's obj");
        Assert.True(File.Exists(Path.Combine(leftBy, "obj", "project.assets.json")));
        string demo = File.ReadAllText(Path.Combine(demos, "Acme.Demo.csproj"));
        Assert.Contains("<RootNamespace>Acme.Demo</RootNamespace>", demo, StringComparison.Ordinal);
        Assert.Contains("<ProjectReference Include=\"../acme.zest/Acme.Zesty.csproj\" />", demo, StringComparison.Ordinal);
        Assert.Contains("<BaseIntermediateOutputPath>../../obj/packages/acme.demo/obj/</BaseIntermediateOutputPath>", demo, StringComparison.Ordinal);
        Assert.DoesNotContain(_game, demo, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<AssemblyName>Acme.Zesty</AssemblyName>", File.ReadAllText(Path.Combine(_game, "packages", "acme.zest", "Acme.Zesty.csproj")), StringComparison.Ordinal);
        Assert.Equal(
            """
            <Solution>
              <Project Path="Made Game.csproj" />
              <Folder Name="/packages/">
                <Project Path="packages/acme.demo/Acme.Demo.csproj" />
                <Project Path="packages/acme.yolk/Acme.Yolk.csproj" />
                <Project Path="packages/acme.zest/Acme.Zesty.csproj" />
              </Folder>
            </Solution>

            """.ReplaceLineEndings(),
            File.ReadAllText(Path.Combine(_game, "Made Game.slnx")));

        Assembly game = GameAssembly.Read(built.Assembly!);
        List<string> notes = [];
        IReadOnlyList<Assembly> packages = GameAssembly.PackagesOf(game, notes);
        Assert.Equal(["Acme.Yolk", "Acme.Zesty", "Acme.Demo"], packages.Select(package => package.GetName().Name));
        Assert.Equal(["acme.yolk", "acme.zest", "acme.demo"], packages.Select(package => package.GetCustomAttribute<AbyssPackageAttribute>()?.Id));

        using World world = World.Create();
        Assert.Equal(["Acme.Zesty.Zest", "Acme.Demo.Spin", "Made.Game.Health"], GameAssembly.RegisterAll(game, packages, world, notes).Select(found => found.Name));
        Assert.Empty(notes);

        // The game's settings that are a class, a page with its rules, as a struct's would be.
        SettingsType shop = Assert.Single(world.SettingsTypes(), type => type.Title == "Shop");
        Assert.NotNull(shop.Shape);
        world.CheckSettings(shop.File);
        Assert.Equal(["The shop sells nothing."], world.SettingsProblems(shop.File).Select(problem => problem.Message));
        Assert.Equal(["Yolking", "Zesting", "Demoing"], packages.SelectMany(AbyssPluginAttribute.In).Select(plugin => plugin.Plugin.Name));
        Assert.Equal(["Yolking", "Zesting", "Demoing", "Gaming"], Program.Plugins(GameProject.Find(_game), game, packages).Select(plugin => plugin.Name));

        // As a built game plays them: each package's plugins, after the packages it needs, then the game's.
        List<string> plugged = [];
        world.Services.Add(plugged);
        using (var schedule = new Schedule(world))
        {
            schedule.AddPlugins(game, packages);
        }

        Assert.Equal(["yolk", "zest", "demo", "game"], plugged);

        string output = Path.GetDirectoryName(built.Assembly)!;
        File.Delete(Path.Combine(output, "Acme.Demo.dll"));
        File.Delete(Path.Combine(output, "Acme.Zesty.dll"));
        File.Delete(Path.Combine(output, "Acme.Yolk.dll"));
    }

    /// <summary>
    /// The game's settings class and its rules, loaded again as a Play loads the game: still a page,
    /// still checked by its rules, which see a change to its values; made as the new load's class; and
    /// nothing of the load before held by them, which is unloaded.
    /// </summary>
    [Fact]
    public void ASettingsClassAndItsRulesAreLoadedAgainWithTheGame()
    {
        GameProject game = GameProject.Find(_game);
        GameBuild built = game.Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));

        using World world = World.Create();
        List<string> notes = [];
        using GameScripts scripts = GameScripts.Open(game, built, built.Library, world, notes);
        Assert.Empty(notes);
        string shop = Assert.Single(world.SettingsTypes(), type => type.Title == "Shop").File;
        Assert.Equal(["The shop sells nothing."], Checked(world, shop));

        WeakReference old = LoadOf(scripts);
        Assert.True(scripts.LoadAgain(world, notes));
        Assert.Empty(notes);

        Assert.Equal("Shop", Assert.Single(world.SettingsTypes(), type => type.File == shop).Title);
        Assert.Equal(["The shop sells nothing."], Checked(world, shop));
        world.UseSettings(shop, """{"abyssSettings": 1, "fields": {"Items": ["Sword"]}}""");
        Assert.Empty(Checked(world, shop));

        Type twin = scripts.Code!.GetType("Made.Game.ShopSettings")!;
        object made = typeof(WorldSettings).GetMethod(nameof(WorldSettings.Settings))!.MakeGenericMethod(twin).Invoke(null, [world])!;
        Assert.Same(twin, made.GetType());

        for (int attempt = 0; attempt < 10 && old.IsAlive; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(old.IsAlive, "the load before is unloaded");
    }

    // What the world finds wrong with the settings in a file, checked now.
    private static IEnumerable<string> Checked(World world, string file) => world.CheckSettings(file).Select(problem => problem.Message);

    // The load the game's scripts are in, held weakly, from a frame that is gone once this returns.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference LoadOf(GameScripts scripts) => new(System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(scripts.Code!));

    /// <summary>
    /// A package's component renamed with its file after the game has built, its assembly beside
    /// the game's, is renamed in its package's code and in the package that needs it, read as their
    /// projects rather than as the assemblies built of them.
    /// </summary>
    [Fact]
    public async Task APackagesComponentIsRenamedWithItsBuildBesideTheGame()
    {
        GameBuild built = GameProject.Find(_game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));

        string was = Path.Combine(_game, "packages", "acme.zest", "scripts", "Zest.cs");
        string now = Path.Combine(_game, "packages", "acme.zest", "scripts", "Tang.cs");
        File.Move(was, now);
        ComponentRenamePlan plan = Assert.IsType<ComponentRenamePlan>(ComponentRenames.Plan(was, now, File.ReadAllText(now), (_, _) => null));
        ComponentRenamed renamed = await ComponentRenames.Rename(_game, plan, ComponentRenames.References(built.Assembly));

        Assert.Null(renamed.Why);
        Assert.Equal([Path.Combine(_game, "packages", "acme.demo", "scripts", "Spin.cs"), now], renamed.Scripts);
        Assert.Contains("Acme.Zesty.Tang.Most", File.ReadAllText(Path.Combine(_game, "packages", "acme.demo", "scripts", "Spin.cs")), StringComparison.Ordinal);
    }

    /// <summary>
    /// A package's NuGet packages are referenced by its project at the versions its manifest says,
    /// copied beside a game that is no executable, where the editor loads them from as the package's
    /// code runs, and listed as the game's restore has them, each with the assemblies it gives the game.
    /// </summary>
    [Fact]
    public void APackagesNuGetPackagesAreReferencedAndCarriedBesideTheGame()
    {
        string project = Path.Combine(_game, "Made Game.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("<OutputType>Exe</OutputType>", string.Empty, StringComparison.Ordinal));
        Package("acme.fast", """ "nuget": { "CommunityToolkit.HighPerformance": "8.4.0" } """, "Pooled.cs", """
            using CommunityToolkit.HighPerformance.Buffers;

            namespace Acme.Fast;

            /// <summary>Text kept once, by a NuGet package's pool.</summary>
            public static class Pooled
            {
                /// <summary>The text, as the pool keeps it.</summary>
                public static string Name(string text) => StringPool.Shared.GetOrAdd(text);
            }
            """);

        GameBuild built = GameProject.Find(_game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));

        Assert.Contains("<PackageReference Include=\"CommunityToolkit.HighPerformance\" Version=\"8.4.0\" />", File.ReadAllText(Path.Combine(_game, "packages", "acme.fast", "Acme.Fast.csproj")), StringComparison.Ordinal);
        string output = Path.GetDirectoryName(built.Assembly)!;
        Assert.True(File.Exists(Path.Combine(output, "CommunityToolkit.HighPerformance.dll")), "beside the game, which is no executable");

        Assembly game = GameAssembly.Read(built.Assembly!);
        List<string> notes = [];
        Assembly fast = GameAssembly.PackagesOf(game, notes).Single(package => package.GetName().Name == "Acme.Fast");
        Assert.Equal("pooled", fast.GetType("Acme.Fast.Pooled")!.GetMethod("Name")!.Invoke(null, ["pooled"]));
        Assert.Empty(notes);

        NuGetPackage used = Assert.Single(GameProject.Find(_game).NuGetPackages(), package => package.Id == "CommunityToolkit.HighPerformance");
        Assert.Equal("8.4.0", used.Version);
        Assert.Equal(["CommunityToolkit.HighPerformance"], used.Assemblies);
        Assert.True(Directory.Exists(used.Folder), "where NuGet keeps it");
        Assert.DoesNotContain(GameProject.Find(_game).NuGetPackages(), package => package.Id.StartsWith("Microsoft.", StringComparison.Ordinal));
    }

    /// <summary>
    /// A package whose manifest names another id than its folder's, an id that is none, or a
    /// namespace that is no C# one, or that needs a package the game has not, or asks for a NuGet
    /// package by no id or at no exact version, stops the build, saying why.
    /// </summary>
    [Fact]
    public void APackageTheBuildCannotMakeAProjectOfStopsIt()
    {
        File.WriteAllText(Path.Combine(_game, "packages", "acme.zest", "package.json"), """{ "abyssPackage": 1, "id": "acme.other", "version": "1.0.0" }""");
        Package("plain", """ "displayName": "Plain" """, "Plain.cs", "namespace Plain;");
        Package("acme.digits", """ "namespace": "Acme.3D" """, "Digits.cs", "namespace Acme.Digits;");
        Package("acme.ranged", """ "nuget": { "Newtonsoft.Json": "[13.0,14.0)", "Bad Id!": "1.0.0", "ZString": "2.*", "Acme.One": "1" } """, "Ranged.cs", "namespace Acme.Ranged;");
        Package("acme.listed", """ "nuget": ["ZString"] """, "Listed.cs", "namespace Acme.Listed;");

        GameBuild built = GameProject.Find(_game).Build();

        Assert.False(built.Built);
        Assert.Contains(built.Errors, error => error.Contains("the package's id is 'acme.other', where it is its folder's name, 'acme.zest'", StringComparison.Ordinal));
        Assert.Contains(built.Errors, error => error.Contains("the package's id is 'plain', where it is its folder's name, 'plain'", StringComparison.Ordinal));
        Assert.Contains(built.Errors, error => error.Contains("acme.digits's namespace is not a C# namespace: 'Acme.3D'", StringComparison.Ordinal));
        Assert.Contains(built.Errors, error => error.Contains("acme.demo needs the package acme.zest, which the game does not have in its packages folder", StringComparison.Ordinal));
        Assert.Contains(built.Errors, error => error.Contains("acme.ranged's NuGet package Newtonsoft.Json asks for '[13.0,14.0)', which is no exact version", StringComparison.Ordinal));
        Assert.Contains(built.Errors, error => error.Contains("acme.ranged's NuGet package ZString asks for '2.*', which is no exact version", StringComparison.Ordinal));
        Assert.Contains(built.Errors, error => error.Contains("acme.ranged's NuGet package Acme.One asks for '1', which is no exact version", StringComparison.Ordinal));
        Assert.Contains(built.Errors, error => error.Contains("acme.ranged's NuGet package 'Bad Id!' is no NuGet package's id", StringComparison.Ordinal));
        Assert.Contains(built.Errors, error => error.Contains("acme.listed's \"nuget\" is not each NuGet package's id and its version", StringComparison.Ordinal));
    }

    /// <summary>
    /// The game's solution, built as <c>dotnet build</c> in the game's folder builds it, with a package's
    /// project it lists gone - its package's folder deleted since the build that wrote the solution - and
    /// one named by a namespace since changed: built at once, the project put back by the game's build.
    /// A solution hook a person wrote is theirs, and the engine's goes with the last package.
    /// </summary>
    [Fact]
    public void TheGamesSolutionBuildsWithAPackagesProjectGone()
    {
        GameBuild built = GameProject.Find(_game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));
        string hook = Path.Combine(_game, "Directory.Solution.targets");
        Assert.Contains("written by the engine beside the game's solution", File.ReadAllText(hook), StringComparison.Ordinal);

        string zest = Path.Combine(_game, "packages", "acme.zest", "Acme.Zesty.csproj");
        string solution = Path.Combine(_game, "Made Game.slnx");
        File.Delete(zest);
        File.WriteAllText(solution, File.ReadAllText(solution).Replace("  </Folder>", "    <Project Path=\"packages/acme.demo/Acme.Older.csproj\" />\n  </Folder>", StringComparison.Ordinal));
        Ran ran = DotNet(_game, "build", solution, "-c", GameProject.Configuration, "-nologo", "-nodeReuse:false");
        Assert.True(ran.Exit == 0, ran.Output);
        Assert.True(File.Exists(zest), "put back by the game's build");
        Assert.DoesNotContain("Acme.Older", File.ReadAllText(solution), StringComparison.Ordinal);

        File.WriteAllText(hook, "<Project />");
        Assert.True(GameProject.Find(_game).Build().Built);
        Assert.Equal("<Project />", File.ReadAllText(hook));

        File.Delete(hook);
        Assert.True(GameProject.Find(_game).Build().Built);
        Assert.True(File.Exists(hook));
        Directory.Delete(Path.Combine(_game, "packages"), recursive: true);
        string program = Path.Combine(_game, GameProject.ScriptsFolder, "Program.cs");
        File.WriteAllText(program, File.ReadAllText(program).Replace(" + (int)Acme.Demo.Spin.Heaviest", string.Empty, StringComparison.Ordinal));
        built = GameProject.Find(_game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));
        Assert.False(File.Exists(hook), "the engine's goes with the last package");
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

    private void Package(string id, string fields, string script, string code)
    {
        string folder = Path.Combine(_game, "packages", id);
        Directory.CreateDirectory(Path.Combine(folder, "scripts"));
        File.WriteAllText(Path.Combine(folder, "package.json"), $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "1.0.0", {{fields}} }""");
        File.WriteAllText(Path.Combine(folder, "scripts", script), code);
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
