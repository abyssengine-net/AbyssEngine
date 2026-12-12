using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A game's keys written by its build to <c>obj/abyss/Addresses.g.cs</c> before it is compiled, as its
/// sidecars say then, and compiled in place of the source generator's: built for real by the SDK, as
/// the editor builds a game.
/// </summary>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class GameKeysBuildTests : IDisposable
{
    private const string Coin = "11111111111111111111111111111111";

    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-keys-" + Guid.NewGuid().ToString("N"));

    public GameKeysBuildTests()
    {
        string engine = Path.Combine(Repository(), "dotnet");
        Directory.CreateDirectory(Path.Combine(_game, "assets", "icons"));
        Directory.CreateDirectory(Path.Combine(_game, GameProject.ScriptsFolder));
        File.WriteAllText(
            Path.Combine(_game, "Keyed Game.csproj"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <RootNamespace>Keyed.Game</RootNamespace>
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
        File.WriteAllText(Path.Combine(_game, GameProject.ScriptsFolder, "Shown.cs"), """
            namespace Keyed.Game;

            /// <summary>What the game shows.</summary>
            public static class Shown
            {
                /// <summary>The coin's address.</summary>
                public static string Coin => Addresses.Icons.Coin.Address;
            }
            """);
        Sidecar("icons/coin.png");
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
    /// The build writes the keys, in the game's namespace, and compiles them with no second set of the
    /// generator's; an address changed while no editor ran is followed by the next build, where code
    /// still naming the key it had no longer compiles.
    /// </summary>
    [Fact]
    public void TheBuildWritesTheKeysAndCompilesThem()
    {
        GameBuild built = GameProject.Find(_game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));
        string keys = Path.Combine(_game, "obj", "abyss", "Addresses.g.cs");
        Assert.Contains("namespace Keyed.Game;", File.ReadAllText(keys), StringComparison.Ordinal);
        Assert.Contains($"Coin = new(\"icons/coin.png\", \"{Coin}\");", File.ReadAllText(keys), StringComparison.Ordinal);

        Sidecar("icons/gold.png");
        GameBuild again = GameProject.Find(_game).Build();
        Assert.False(again.Built);
        Assert.Contains(again.Errors, error => error.Contains("CS0117", StringComparison.Ordinal) && error.Contains("Coin", StringComparison.Ordinal));
        Assert.Contains($"Gold = new(\"icons/gold.png\", \"{Coin}\");", File.ReadAllText(keys), StringComparison.Ordinal);
    }

    private void Sidecar(string address) =>
        File.WriteAllText(Path.Combine(_game, "assets", "icons", "coin.png.abyss"), $$"""{ "version": 1, "guid": "{{Coin}}", "address": "{{address}}" }""");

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
