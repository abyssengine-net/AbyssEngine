using System.Reflection;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A package's native library: the engine's Physics 2D package, as the repository keeps it, with
/// Box2D's library the editor's build made for this machine in its native folder. A game with it
/// built for real: the library beside the game, and not another platform's; and the package's C#
/// calling it, loaded into the editor, from the editor's own copy, so the game's build can be
/// written over while the editor has it.
/// </summary>
[Collection(CargoCollection.Name)]
[Trait("Category", "Build")]
public sealed class NativePackageTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-native-" + Guid.NewGuid().ToString("N"));

    /// <summary>The engine's library as this machine's runtime names it: box2d.dll, libbox2d.so, libbox2d.dylib.</summary>
    private static string Box2D => OperatingSystem.IsWindows() ? "box2d.dll" : OperatingSystem.IsMacOS() ? "libbox2d.dylib" : "libbox2d.so";

    public NativePackageTests()
    {
        string engine = Path.Combine(Repository(), "dotnet");
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, GameProject.ScriptsFolder));
        File.WriteAllText(
            Path.Combine(_game, "Physical Game.csproj"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <RootNamespace>Physical.Game</RootNamespace>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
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
            namespace Physical.Game;

            /// <summary>Starts it.</summary>
            public static class Program
            {
                /// <summary>What the game exits with.</summary>
                [System.STAThread]
                public static int Main(string[] args) => AbyssGame.Run(args);
            }
            """);

        string physics = Path.Combine(Repository(), "packages", "abyss.physics2d");
        string library = Path.Combine(physics, PackagePath.Native, System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, Box2D);
        Assert.True(File.Exists(library), $"the editor's build makes {library}, and the tests build the editor");

        string package = Path.Combine(_game, "packages", "abyss.physics2d");
        foreach (string file in Directory.EnumerateFiles(physics, "*", SearchOption.AllDirectories).Where(file => !file.Contains(Path.DirectorySeparatorChar + PackagePath.Native + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            Copy(file, Path.Combine(package, Path.GetRelativePath(physics, file)));
        }

        Copy(library, Path.Combine(package, PackagePath.Native, System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, Box2D));
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(package, PackagePath.Native, "elsewhere-x64")).FullName, "libelsewhere.so"), "not this machine's");

        static void Copy(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, to);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (Exception busy) when (busy is IOException or UnauthorizedAccessException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    [Fact]
    public void APackagesNativeLibraryIsBesideTheGameAndCalledFromTheEditorsCopy()
    {
        GameBuild built = GameProject.Find(_game).Build();
        Assert.True(built.Built, string.Join("\n", built.Errors));

        string output = Path.GetDirectoryName(built.Assembly)!;
        string beside = Path.Combine(output, Box2D);
        Assert.Equal(File.ReadAllBytes(Path.Combine(_game, "packages", "abyss.physics2d", PackagePath.Native, System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, Box2D)), File.ReadAllBytes(beside));
        Assert.False(File.Exists(Path.Combine(output, "libelsewhere.so")), "only this machine's runtime's libraries are beside the game");

        Assembly game = GameAssembly.Read(built.Assembly!);
        List<string> notes = [];
        Assembly physics = Assert.Single(GameAssembly.PackagesOf(game, notes), package => package.GetName().Name == "Abyss.Physics2D");
        Assert.Empty(notes);

        object version = physics.GetType("Abyss.Physics2D.Box2D", throwOnError: true)!.GetMethod("GetVersion")!.Invoke(null, null)!;
        Assert.Equal("3.1.1", version.ToString());

        // The game's own copy is free to be built over: what the editor loaded is its own.
        using (File.Open(beside, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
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
