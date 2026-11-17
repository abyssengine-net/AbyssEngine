using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Where a material file is written: under the game's assets, or a package's.</summary>
public sealed class MaterialFileSaverTests
{
    /// <summary>A material of the game's is under its asset root, one of a package's under its package's assets, one of a package not known under neither.</summary>
    [Fact]
    public void APackagesMaterialIsWrittenInItsPackage()
    {
        string root = Path.Combine("game", "assets");
        string package = Path.Combine("game", "packages", "acme.demo");
        var saver = new MaterialFileSaver { Root = root, Packages = new Dictionary<string, string> { ["acme.demo"] = package } };

        Assert.Equal(Path.Combine(root, "materials", "red.mat"), saver.OnDisk("materials/red.mat"));
        Assert.Equal(Path.Combine(package, "assets", "materials", "red.mat"), saver.OnDisk("acme.demo://materials/red.mat"));
        Assert.Equal(Path.Combine(root, "materials", "red.mat"), saver.OnDisk("acme.other://materials/red.mat"));
    }
}
