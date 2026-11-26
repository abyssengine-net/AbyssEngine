namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A material's Shader list, named from where each shader is: its file's name as words, its folders
/// as submenus, a package's under its name; and searched by name or by where a shader is.
/// </summary>
public sealed class ShaderChoicesTests
{
    private static readonly string[] Shaders =
    [
        "glow.wesl",
        "coolfx.wesl",
        "effects/fire_ball.wesl",
        "effects/water/NewLitShader.wesl",
        "ui/pause-menu.wesl",
        "twin.wesl",
        "twin.wgsl",
        "zeta.tools://a.wesl",
        "acme.demo://stripes.wesl",
        "acme.demo://fx/spark.wgsl",
    ];

    private static string PackageName(string id) => id == "acme.demo" ? "Acme Demo" : id;

    /// <summary>
    /// Bevy's own surface first; the game's folders, each a submenu, before its shaders, both by
    /// name; then each package's under its name. A name is its file's as words, without its
    /// extension, but where another in its folder would read the same.
    /// </summary>
    [Fact]
    public void ShadersAreNamedAndFoldedByWhereTheyAre()
    {
        ShaderTree tree = ShaderChoices.TreeOf(Shaders, PackageName);

        Assert.Equal(MaterialFileViewModel.StandardName, tree.Standard.Shader);
        Assert.Equal(["Effects", "UI"], tree.Game.Folders.Select(folder => folder.Name));
        Assert.Equal(["Coolfx", "Glow", "twin.wesl", "twin.wgsl"], tree.Game.Shaders.Select(choice => choice.Name));

        ShaderFolder effects = tree.Game.Folders[0];
        Assert.Equal(["Water"], effects.Folders.Select(folder => folder.Name));
        Assert.Equal(["Fire Ball"], effects.Shaders.Select(choice => choice.Name));
        ShaderChoice lit = Assert.Single(effects.Folders[0].Shaders);
        Assert.Equal(("effects/water/NewLitShader.wesl", "New Lit Shader", "Effects / Water / New Lit Shader"), (lit.Shader, lit.Name, lit.Title));
        Assert.Equal("Pause Menu", Assert.Single(tree.Game.Folders[1].Shaders).Name);

        Assert.Equal(["Acme Demo", "zeta.tools"], tree.Packages.Select(package => package.Name));
        ShaderFolder acme = tree.Packages[0];
        Assert.Equal(["Stripes"], acme.Shaders.Select(choice => choice.Name));
        ShaderChoice spark = Assert.Single(Assert.Single(acme.Folders).Shaders);
        Assert.Equal(("acme.demo://fx/spark.wgsl", "Acme Demo / Fx / Spark", true), (spark.Shader, spark.Title, spark.Packaged));
        Assert.Equal("Acme Demo / Fx", spark.Place);

        Assert.Equal(
            ["Standard", "New Lit Shader", "Fire Ball", "Pause Menu", "Coolfx", "Glow", "twin.wesl", "twin.wgsl", "Spark", "Stripes", "A"],
            ShaderChoices.Of(Shaders, PackageName).Select(choice => choice.Name));
        Assert.Equal("Standard", tree.Standard.Title);
    }

    /// <summary>
    /// A search finds a shader by its name, first where its name starts so, then where it has it
    /// anywhere, then by its folders, its package or its path; nothing for what names none, and
    /// every shader for no search.
    /// </summary>
    [Fact]
    public void AShaderIsFoundByNameOrByWhereItIs()
    {
        IReadOnlyList<ShaderChoice> all = ShaderChoices.Of(Shaders, PackageName);
        string[] Found(string search) => [.. ShaderChoices.Matching(all, search).Select(choice => choice.Name)];

        Assert.Equal(["Fire Ball"], Found("fire"));
        Assert.Equal(["Fire Ball"], Found(" BALL "));
        Assert.Equal(["Standard", "Stripes"], Found("st"));
        Assert.Equal(["Coolfx", "Spark"], Found("fx"));
        Assert.Equal(["A", "Standard", "New Lit Shader", "Fire Ball", "Pause Menu", "Spark", "Stripes"], Found("a"));
        Assert.Equal(["New Lit Shader", "Fire Ball"], Found("effects"));
        Assert.Equal(["New Lit Shader"], Found("newlit"));
        Assert.Equal(["Spark", "Stripes"], Found("acme"));
        Assert.Equal(["Coolfx", "Glow", "Spark", "Stripes", "A"], Found("o"));
        Assert.Empty(Found("nothing"));
        Assert.Equal(all.Count, Found("").Length);
    }
}
