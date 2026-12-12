using System.Diagnostics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// What a Build Profile tells the compiler, built for real by the SDK: the picked profile's symbols from the
/// game's cache, where the editor keeps them, for the game's C# and its packages' alike; a build's own, given
/// on the command line, over them; and the packages a build leaves out, not built at all.
/// </summary>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class BuildProfileSymbolsTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-symbols-" + Guid.NewGuid().ToString("N"));

    /// <summary>What the last build run said, for a failed assertion to show.</summary>
    private string _said = string.Empty;

    public BuildProfileSymbolsTests()
    {
        string engine = Path.Combine(Repository(), "dotnet");
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, GameProject.ScriptsFolder));
        File.WriteAllText(
            Path.Combine(_game, "Symbolic.csproj"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <RootNamespace>Symbolic</RootNamespace>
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

        // Each compiles with STEAM alone: without it, each names what is not there.
        File.WriteAllText(Path.Combine(_game, GameProject.ScriptsFolder, "Store.cs"), """
            namespace Symbolic;

            /// <summary>The store the game is sold in.</summary>
            public static class Store
            {
            #if STEAM
                /// <summary>Its name.</summary>
                public static string Name => "Steam";
            #else
                /// <summary>Its name.</summary>
                public static string Name => NoStore;
            #endif
            }
            """);
        string package = Path.Combine(_game, "packages", "acme.shelf");
        Directory.CreateDirectory(Path.Combine(package, "scripts"));
        File.WriteAllText(Path.Combine(package, "package.json"), """{ "abyssPackage": 1, "id": "acme.shelf", "version": "1.0.0" }""");
        File.WriteAllText(Path.Combine(package, "scripts", "Shelf.cs"), """
            namespace Acme.Shelf;

            /// <summary>What the package sells.</summary>
            public static class Shelf
            {
            #if STEAM
                /// <summary>How many.</summary>
                public static int Items => 1;
            #else
                /// <summary>How many.</summary>
                public static int Items => NoShelf;
            #endif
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
    /// With no profile picked, the game is compiled with no symbol of its own; picked, the profile's symbols are
    /// in the cache's MSBuild file, which the game's project and its package's read; and a build that gives its
    /// own on the command line - none, or others - is compiled with those alone.
    /// </summary>
    [Fact]
    public void ThePickedProfilesSymbolsAreCompiledWith_AndABuildsOwnOverThem()
    {
        GameBuild none = GameProject.Find(_game).Build();
        Assert.False(none.Built);
        Assert.Contains(none.Errors, error => error.Contains("NoShelf", StringComparison.Ordinal));

        var picked = new BuildProfile("windows-steam", "Steam", "Windows") { Defines = { "STEAM" } };
        new BuildSettings { Profiles = [picked] }.Write(_game);
        Assert.Null(BuildProfiles.Keep(_game, picked));
        string props = Path.Combine(_game, TextureCache.FolderName, BuildProfiles.DefinesFile);
        Assert.Contains("<AbyssDefines Condition=\"'$(AbyssDefines)' == ''\">STEAM</AbyssDefines>", File.ReadAllText(props), StringComparison.Ordinal);
        GameBuild steam = GameProject.Find(_game).Build();
        Assert.True(steam.Built, string.Join("\n", steam.Errors));

        Assert.True(Built(GameProject.DefinesArgument([])) != 0, _said);
        Assert.True(Built(GameProject.DefinesArgument(["DEMO", "STEAM"])) == 0, _said);
    }

    /// <summary>
    /// A package a build leaves out is not built - its C# here does not compile - and the rest are, the ids given
    /// on the command line as the editor gives them, escaped.
    /// </summary>
    [Fact]
    public void APackageLeftOutIsNotBuilt()
    {
        string broken = Path.Combine(_game, "packages", "acme.broken");
        Directory.CreateDirectory(Path.Combine(broken, "scripts"));
        File.WriteAllText(Path.Combine(broken, "package.json"), """{ "abyssPackage": 1, "id": "acme.broken", "version": "1.0.0" }""");
        File.WriteAllText(Path.Combine(broken, "scripts", "Broken.cs"), "namespace Acme.Broken; public static class Broken { public static int Nothing => NotThere; }");

        string steam = GameProject.DefinesArgument(["STEAM"]);
        Assert.True(Built(steam, GameProject.LeftOutArgument([])) != 0, _said);
        Assert.True(Built(steam, GameProject.LeftOutArgument(["acme.other", "acme.broken"])) == 0, _said);
    }

    /// <summary>
    /// The game's code using a package the picked profile leaves out is an error as the editor compiles it, which a
    /// code editor reads from the same file; a build of a profile that takes the package compiles it, as it is told
    /// its own profile rather than the picked one.
    /// </summary>
    [Fact]
    public void UsingAPackageThePickedProfileLeavesOutIsAnError()
    {
        File.WriteAllText(Path.Combine(_game, GameProject.ScriptsFolder, "Counter.cs"), """
            namespace Symbolic;

            /// <summary>What the game counts on the shelf.</summary>
            public static class Counter
            {
                /// <summary>How many.</summary>
                public static int Count => Acme.Shelf.Shelf.Items;
            }
            """);
        var steam = new BuildProfile("windows-steam", "Steam", "Windows") { Defines = { "STEAM" } };
        var other = new BuildProfile("windows-other", "Other", "Windows") { Defines = { "STEAM" } };
        new BuildSettings { Profiles = [steam, other] }.Write(_game);
        PackageList.Write(_game, [new ListedPackage("acme.shelf", "1.0.0", PackageSource.Project) { Profiles = ["windows-other"] }]);
        Assert.Null(BuildProfiles.Keep(_game, steam));

        GameBuild picked = GameProject.Find(_game).Build();
        Assert.False(picked.Built);
        Assert.Contains(picked.Errors, error => error.Contains("ABYSS069", StringComparison.Ordinal) && error.Contains("Steam's builds leave out", StringComparison.Ordinal));

        Assert.True(Built(GameProject.DefinesArgument(["STEAM"]), GameProject.LeftOutArgument([]), "-p:AbyssBuildProfile=windows-other") == 0, _said);
    }

    /// <summary><c>dotnet build</c> of the game with <paramref name="told"/> on its command line, as a build of a profile is given them; its exit code.</summary>
    private int Built(params string[] told)
    {
        var start = new ProcessStartInfo(DotNetSdk.Find())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _game,
        };

        foreach (string argument in (string[])["build", Path.Combine(_game, "Symbolic.csproj"), "-nologo", "-nodeReuse:false", "-v:q", .. told])
        {
            start.ArgumentList.Add(argument);
        }

        // As the editor runs it: not as this test host's MSBuild.
        foreach (string variable in start.Environment.Keys.Where(name => name.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) || name.Equals("DOTNET_HOST_PATH", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(variable);
        }

        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        _said = output.Result + errors.Result;
        return process.ExitCode;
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
