using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The engine's own packages the editor carries, offered to the package registry as it starts: each
/// put in at its version, its native libraries with it; nothing done where the registry holds it as
/// it is; put in again where it changed; one whose manifest cannot be read said and passed over; an
/// editor carrying none doing nothing.
/// </summary>
public sealed class EnginePackagesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-engine-packages-{Guid.NewGuid():N}");

    private string Carried => Path.Combine(_root, "editor", EnginePackages.FolderName);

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

    private void Write(string path, string text)
    {
        string full = Path.Combine(Carried, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    [Fact]
    public void TheEditorsPackagesArePutInTheRegistry()
    {
        var registry = new PackageRegistry(Path.Combine(_root, "registry"));
        Assert.Empty(Offered().Said);
        Assert.Empty(Offered().Refused);

        Write("abyss.physics2d/package.json", """{ "abyssPackage": 1, "id": "abyss.physics2d", "displayName": "Physics 2D", "version": "0.1.0" }""");
        Write("abyss.physics2d/scripts/Box2D.cs", "namespace Abyss.Physics2D;");
        Write("abyss.physics2d/native/win-x64/box2d.dll", "MZ");
        Write("abyss.broken/package.json", "{ not one");
        Write("notes/readme.txt", "not a package");

        (IReadOnlyList<string> said, IReadOnlyList<string> refused) = Offered();

        string archive = registry.ArchiveOf("abyss.physics2d", "0.1.0");
        Assert.Equal([$"the engine's package abyss.physics2d offered to every game, in the registry: {archive}"], said);
        Assert.StartsWith("the engine's package abyss.broken could not be put in the registry: ", Assert.Single(refused), StringComparison.Ordinal);
        Assert.Contains("native/win-x64/box2d.dll", PackageArchive.Read(archive).Files.Hashes.Keys);
        Assert.Equal("abyss.physics2d", Assert.Single(registry.Packages()).Id);

        Assert.Empty(Offered().Said);

        Write("abyss.physics2d/native/win-x64/box2d.dll", "MZ, built again");
        Assert.Single(Offered().Said);

        (IReadOnlyList<string> Said, IReadOnlyList<string> Refused) Offered() => EnginePackages.Offer(Carried, registry);
    }
}
