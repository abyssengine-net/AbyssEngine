using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game's shaders in the project browser: <c>shaders</c>, a top-level folder beside <c>assets</c>
/// and <c>scripts</c>, where a lit or an unlit shader is made and a shader opens in a code editor.
/// </summary>
public sealed class ProjectShadersTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-shaders-{Guid.NewGuid():N}");

    public ProjectShadersTests()
    {
        Make("Game.csproj", "<Project />");
        Make("assets/textures/wall.png", "wall");
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Make("shaders/glow.wgsl", "// glow");
        Make("shaders/common/noise.wgsl", "// noise");
    }

    private string Assets => Path.Combine(_game, "assets");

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

    private void Make(string path, string text)
    {
        string full = In(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string In(string path) => Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel();
        project.Scan(Assets, AssetDatabase.Open(Assets), ["shaders", "scripts"]);
        return project;
    }

    private static AssetEntryViewModel Row(ProjectViewModel project, string path) =>
        project.Entries.Single(entry => entry.Path == path);

    /// <summary>
    /// The shaders are a top-level folder before the scripts; a shader is a shader, opened in a code
    /// editor as a script is, and the engine is not asked to load it as an asset.
    /// </summary>
    [Fact]
    public void AShaderIsAFileOfItsOwnKind()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(project.Tops[1]);

        Assert.Equal(["assets", "shaders", "scripts"], project.Tops.Select(top => top.Name));
        AssetEntryViewModel glow = Row(project, "shaders/glow.wgsl");

        Assert.Equal(AssetFlavor.Shader, glow.Flavor);
        Assert.True(glow.IsShader);
        Assert.False(glow.IsScript);
        Assert.False(glow.Loadable);
        Assert.True(glow.Usable);
        Assert.Equal(["Shader"], glow.Kinds);
        Assert.Equal("a shader, which a material runs: opens in the code editor", glow.Report);

        string? opened = null;
        project.OpenRequested += path => opened = path;
        project.RequestAction(glow);
        Assert.Equal(In("shaders/glow.wgsl"), opened);
    }

    /// <summary>
    /// A shader picked is shown in the inspector as a shader: what its variants compiled to, by its
    /// path in the shaders as the engine knows it, and its text under them.
    /// </summary>
    [Fact]
    public void AShaderPickedShowsItsText()
    {
        ProjectViewModel project = Scanned();
        project.ShadersFolder = "shaders";
        project.OpenFolder(project.Tops[2]);
        project.Picked = Row(project, "shaders/glow.wgsl");

        var shown = Assert.IsType<ShaderViewModel>(project.Inspected);
        Assert.Equal("shader", shown.Kind);
        Assert.Equal("glow.wgsl", shown.Shader);
        Assert.Empty(shown.Rows);
        Assert.Equal("shader", shown.Text.Kind);
        Assert.Empty(shown.Text.Assembly);
        Assert.Empty(shown.Text.Components);
    }

    /// <summary>
    /// A lit shader and an unlit one are made in the open folder of the shaders, from the templates,
    /// picked and with their names being typed; each again is numbered.
    /// </summary>
    [Fact]
    public void AShaderIsMadeInTheShadersWithItsNameBeingTyped()
    {
        ProjectViewModel project = Scanned();
        project.ShadersFolder = "shaders";
        project.OpenFolder(project.FolderAt("shaders/common")!);

        Assert.Null(project.Making.WhyNoShader);
        FileChange lit = project.Making.NewShader(ShaderTemplate.Lit)!;

        Assert.True(lit.Done);
        Assert.Equal("made the shader shaders/common/NewLitShader.wesl", lit.Said);
        Assert.Equal(ShaderTemplates.Lit, File.ReadAllText(In("shaders/common/NewLitShader.wesl")));
        Assert.Equal("shaders/common/NewLitShader.wesl", project.Picked!.Path);
        Assert.Same(project.Picked, project.Renaming);
        project.EndRename(false);

        Assert.Equal("shaders/common/NewUnlitShader.wesl", project.Making.NewShader(ShaderTemplate.Unlit)!.To);
        Assert.Equal(ShaderTemplates.Unlit, File.ReadAllText(In("shaders/common/NewUnlitShader.wesl")));
        project.EndRename(false);

        Assert.Equal("shaders/common/NewLitShader1.wesl", project.Making.NewShader(ShaderTemplate.Lit)!.To);

        project.EndRename(false);

        // A UI element's, from its own template: what Bevy gives a UI material.
        Assert.Equal("shaders/common/NewUiShader.wesl", project.Making.NewShader(ShaderTemplate.Ui)!.To);
        Assert.Equal(ShaderTemplates.Ui, File.ReadAllText(In("shaders/common/NewUiShader.wesl")));
        Assert.Equal(ShaderKind.Ui, ShaderKinds.Of(ShaderTemplates.Ui));
        Assert.Equal(ShaderKind.Mesh, ShaderKinds.Of(ShaderTemplates.Lit));
        Assert.Equal(ShaderKind.Mesh, ShaderKinds.Of(ShaderTemplates.Unlit));

        // A text's, drawing its letters: what the engine gives a text material.
        Assert.Equal("shaders/common/NewTextShader.wesl", project.Making.NewShader(ShaderTemplate.Text)!.To);
        Assert.Equal(ShaderTemplates.Text, File.ReadAllText(In("shaders/common/NewTextShader.wesl")));
        Assert.Equal(ShaderKind.Text, ShaderKinds.Of(ShaderTemplates.Text));
        project.EndRename(false);

        // Each given an identity, as every asset is, which a material file names its shader by too.
        foreach (string shader in (string[])["shaders/glow.wgsl", "shaders/common/NewLitShader.wesl", "shaders/common/NewUnlitShader.wesl", "shaders/common/NewLitShader1.wesl", "shaders/common/NewUiShader.wesl", "shaders/common/NewTextShader.wesl"])
        {
            Assert.True(File.Exists(In(shader) + AssetDatabase.Sidecar), shader);
            Assert.True(project.IdentityOf(shader).Known, shader);
        }

        Assert.Equal(7, Directory.GetFiles(In("shaders"), "*" + AssetDatabase.Sidecar, SearchOption.AllDirectories).Length);
        Assert.True(project.IdentityOf("shaders/common/noise.wgsl").Known, "and the one that was there");
    }

    /// <summary>
    /// No shader is made outside the shaders, or with no game: the menu says why, and making one
    /// there makes nothing.
    /// </summary>
    [Fact]
    public void AShaderIsMadeOnlyInTheShaders()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(project.Tops[2]);

        Assert.Equal("No game is open, and a shader is made in a game's shaders", project.Making.WhyNoShader);
        Assert.Null(project.Making.NewShader(ShaderTemplate.Lit));

        project.ShadersFolder = "shaders";
        project.OpenFolder(project.FolderAt("assets/textures")!);

        Assert.Equal("A shader is made in the shaders folder, beside the assets", project.Making.WhyNoShader);
        Assert.Null(project.Making.NewShader(ShaderTemplate.Unlit));
        Assert.Empty(Directory.GetFiles(_game, "New*Shader*", SearchOption.AllDirectories));

        Assert.True(project.TakesShaders(project.FolderAt("shaders/common")!));
        Assert.False(project.TakesShaders(project.FolderAt("scripts")!));
    }

    /// <summary>
    /// A file or a folder is asked to be shown in the platform's file manager by its whole path -
    /// what a shader needs the first time, to choose a program for it - and the open folder when
    /// nothing is said; with no project there is nothing to show.
    /// </summary>
    [Fact]
    public void AFileOrAFolderIsShownWhereItIsOnTheDisk()
    {
        ProjectViewModel project = Scanned();
        List<string> shown = [];
        project.RevealRequested += shown.Add;
        project.OpenFolder(project.FolderAt("shaders/common")!);

        Assert.True(project.Reveal(Row(project, "shaders/common/noise.wgsl")));
        Assert.True(project.Reveal(project.FolderAt("shaders")!));
        Assert.True(project.Reveal(null));

        Assert.Equal([In("shaders/common/noise.wgsl"), In("shaders"), In("shaders/common")], shown);

        var none = new ProjectViewModel();
        none.RevealRequested += shown.Add;
        Assert.False(none.Reveal(null));
        Assert.Equal(3, shown.Count);
    }

    /// <summary>A shader saved is heard once things are quiet, by its path in the folder, once.</summary>
    [Fact]
    public async Task AShaderSavedIsHeardOnce()
    {
        using var watcher = new SaveWatcher(In("shaders"), "*.wgsl");
        Assert.True(watcher.Watching);

        File.WriteAllText(In("shaders/common/noise.wgsl"), "// noise, again");
        File.WriteAllText(In("shaders/notes.txt"), "not a shader");

        IReadOnlyList<string> heard = [];
        for (int attempt = 0; attempt < 100 && heard.Count == 0; attempt++)
        {
            await Task.Delay(50);
            heard = watcher.Due();
        }

        Assert.Equal(["common/noise.wgsl"], heard);
        Assert.Empty(watcher.Due());

        // And each is given once: a save after is heard alone.
        File.WriteAllText(In("shaders/glow.wgsl"), "// glow, again");
        heard = [];
        for (int attempt = 0; attempt < 100 && heard.Count == 0; attempt++)
        {
            await Task.Delay(50);
            heard = watcher.Due();
        }

        Assert.Equal(["glow.wgsl"], heard);
    }

    /// <summary>A folder that is not there is watched by nothing, which is not a mistake.</summary>
    [Fact]
    public void NoShadersFolderIsWatchedByNothing()
    {
        using var watcher = new SaveWatcher(In("nowhere"), "*.wgsl");

        Assert.False(watcher.Watching);
        Assert.Empty(watcher.Due());
    }
}
