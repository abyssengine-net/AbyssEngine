using System.Diagnostics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The symbols of a Build Profile reaching the compiler, built for real by the SDK: the picked profile's from
/// the game's cache, where the editor keeps them, for the game's C# and its packages' alike; and a build's own,
/// given on the command line, over them.
/// </summary>
[Collection(CargoCollection.Name)]
public sealed class BuildProfileSymbolsTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-symbols-" + Guid.NewGuid().ToString("N"));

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

        Assert.Null(BuildProfiles.Keep(_game, new BuildProfile("windows-steam", "Steam", "Windows") { Defines = { "STEAM" } }));
        string props = Path.Combine(_game, TextureCache.FolderName, BuildProfiles.DefinesFile);
        Assert.Contains("<AbyssDefines Condition=\"'$(AbyssDefines)' == ''\">STEAM</AbyssDefines>", File.ReadAllText(props), StringComparison.Ordinal);
        GameBuild steam = GameProject.Find(_game).Build();
        Assert.True(steam.Built, string.Join("\n", steam.Errors));

        Assert.NotEqual(0, Built(GameProject.DefinesArgument([])));
        Assert.Equal(0, Built(GameProject.DefinesArgument(["DEMO", "STEAM"])));
    }

    /// <summary><c>dotnet build</c> of the game with <paramref name="defines"/> on its command line, as a build of a profile is given them; its exit code.</summary>
    private int Built(string defines)
    {
        var start = new ProcessStartInfo(DotNetSdk.Find())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _game,
        };

        foreach (string argument in (string[])["build", Path.Combine(_game, "Symbolic.csproj"), "-nologo", "-nodeReuse:false", "-v:q", defines])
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
        _ = output.Result + errors.Result;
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
