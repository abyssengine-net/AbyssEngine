using System.Text;
using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Tooling.Tests;

public sealed class StoreRulesTests
{
    /// <summary>A picture is told by its first bytes, as the store tells it: PNG, JPEG, WebP and GIF are, SVG and the rest not.</summary>
    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }, true)]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, true)]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x45, 0x42, 0x50 }, true)]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x41, 0x56, 0x45 }, false)]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, true)]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E }, false)]
    [InlineData(new byte[] { }, false)]
    public void PicturesAreToldByTheirFirstBytes(byte[] bytes, bool picture) =>
        Assert.Equal(picture, StoreRules.IsPicture(bytes));

    [Fact]
    public void SvgIsNoPicture() =>
        Assert.False(StoreRules.IsPicture(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")));

    /// <summary>A package's category is one of the store's, any but a template's; a description one line of 200 characters at most.</summary>
    [Fact]
    public void CategoriesAndDescriptionsAreTheStoresOwn()
    {
        Assert.Null(StoreRules.CategoryProblemOf(null));
        Assert.Null(StoreRules.CategoryProblemOf("tools/physics"));
        Assert.Null(StoreRules.CategoryProblemOf("2d/fonts"));
        Assert.NotNull(StoreRules.CategoryProblemOf("tools"));
        Assert.NotNull(StoreRules.CategoryProblemOf("templates/starter"));
        Assert.NotNull(StoreRules.CategoryProblemOf("Physics"));

        Assert.Null(StoreRules.DescriptionProblemOf(null));
        Assert.Null(StoreRules.DescriptionProblemOf(new string('a', 200)));
        Assert.NotNull(StoreRules.DescriptionProblemOf(new string('a', 201)));
        Assert.NotNull(StoreRules.DescriptionProblemOf("One.\r\nTwo."));
    }

    /// <summary>
    /// The engine's own packages are ones the store takes, each in one of its categories: they are published from
    /// this repository, and the store refuses an upload that breaks its rules.
    /// </summary>
    [Fact]
    public void TheEnginesOwnPackagesAreOnesTheStoreTakes()
    {
        string[] packages = [.. Directory.EnumerateDirectories(Path.Combine(Repository(), "packages")).Where(folder => File.Exists(Path.Combine(folder, "package.json")))];
        Assert.NotEmpty(packages);
        foreach (string folder in packages)
        {
            PackageManifest manifest = PackageManifest.Read(folder);
            Assert.True(StoreRules.ProblemsOf(folder, manifest) is [], $"{manifest.Id}: {string.Join("; ", StoreRules.ProblemsOf(folder, manifest))}");
            Assert.NotNull(StoreCategories.Of(manifest.Category));
        }
    }

    private static string Repository([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
}
