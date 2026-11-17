using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A script as the inspector shows it: its text, its lines as a code editor numbers them, and
/// what the editor knows of the game it is built into.
/// </summary>
public sealed class ScriptViewModelTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-script-{Guid.NewGuid():N}");

    public ScriptViewModelTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private string Written(string text)
    {
        string path = Path.Combine(_folder, "Spin.cs");
        File.WriteAllText(path, text);
        return path;
    }

    private static ScriptViewModel Shown(string onDisk, ScriptReading? reading = null) =>
        new("scripts/Spin.cs", onDisk, reading, _ => { });

    /// <summary>
    /// A line a tab starts, or has in it, has spaces to the next of every four columns; a line
    /// break of either kind ends a line, and the one after the last line is not another.
    /// </summary>
    [Fact]
    public void ALineIsShownAsACodeEditorShowsIt()
    {
        ScriptViewModel script = Shown(Written("struct Spin\r\n{\r\n\tfloat x;\tfloat y;\r\n  \t// z\n}\r\n"));

        Assert.Equal(["struct Spin", "{", "    float x;    float y;", "    // z", "}"], script.Lines);
        Assert.Equal(0, script.More);
        Assert.Empty(script.Note);
    }

    /// <summary>A file longer than the preview shows as many lines as it may, and says how many more it has.</summary>
    [Fact]
    public void ALongFileSaysHowManyMoreLinesItHas()
    {
        string text = string.Join('\n', Enumerable.Range(1, ScriptViewModel.MostLines + 7).Select(line => $"// {line}"));

        ScriptViewModel script = Shown(Written(text));

        Assert.Equal(ScriptViewModel.MostLines, script.Lines.Count);
        Assert.Equal($"// {ScriptViewModel.MostLines}", script.Lines[^1]);
        Assert.Equal(7, script.More);
    }

    /// <summary>
    /// A file that cannot be read says why and shows nothing, until it can be; read again with
    /// nothing changed, it says it is as it was.
    /// </summary>
    [Fact]
    public void AFileThatCannotBeReadSaysWhy()
    {
        string path = Path.Combine(_folder, "Spin.cs");
        ScriptViewModel script = Shown(path, new ScriptReading(() => "Game.dll", _ => [new ScriptComponent("Spin", "Spin")], _ => true));

        Assert.StartsWith("could not be read: ", script.Note, StringComparison.Ordinal);
        Assert.Empty(script.Lines);
        Assert.Empty(script.Components);
        Assert.Empty(script.NoComponents);
        Assert.False(script.Reread());

        Written("struct Spin { }");
        Assert.True(script.Reread());
        Assert.Empty(script.Note);
        Assert.Equal(["struct Spin { }"], script.Lines);
        Assert.Equal("Spin", Assert.Single(script.Components).Name);
        Assert.False(script.Reread());
    }

    /// <summary>
    /// Written again where it is, a script is read again when asked whether it changed, and not
    /// when it has not; gone, it says it cannot be read.
    /// </summary>
    [Fact]
    public void AScriptWrittenWhereItIsIsReadAgain()
    {
        string path = Written("struct Spin { }");
        ScriptViewModel script = Shown(path, new ScriptReading(() => "Game.dll", text => [.. text.Split(' ').Skip(1).Take(1).Select(name => new ScriptComponent(name, name))], _ => true));
        Assert.False(script.Refresh());

        Written("struct Spinning { }");
        Assert.True(script.Refresh());
        Assert.Equal(["struct Spinning { }"], script.Lines);
        Assert.Equal("Spinning", Assert.Single(script.Components).Name);
        Assert.False(script.Refresh());

        File.Delete(path);
        Assert.True(script.Refresh());
        Assert.StartsWith("could not be read: ", script.Note, StringComparison.Ordinal);
        Assert.Empty(script.Lines);
    }

    /// <summary>
    /// The assembly is the file the game's last build made; before one has, it says the game has
    /// not built; with no game, there is none.
    /// </summary>
    [Fact]
    public void TheAssemblyIsTheOneTheGameLastBuilt()
    {
        string path = Written("struct Spin { }");
        string? built = null;
        var reading = new ScriptReading(() => built, _ => [], _ => false);

        Assert.Equal("none yet: the game has not built", Shown(path, reading).Assembly);

        built = "Game.dll";
        Assert.Equal("Game.dll", Shown(path, reading).Assembly);
        Assert.Empty(Shown(path).Assembly);
    }

    /// <summary>Whether the loaded build has a component is asked as it is shown, so a build loading changes it.</summary>
    [Fact]
    public void AComponentIsInTheBuildOnceItHasLoaded()
    {
        var loaded = new HashSet<string>();
        var reading = new ScriptReading(() => "Game.dll", _ => [new ScriptComponent("SpinData", "Spin")], loaded.Contains);
        ScriptViewModel script = Shown(Written("struct SpinData { }"), reading);
        ScriptComponentViewModel spin = Assert.Single(script.Components);

        Assert.Equal(("SpinData", "Spin"), (spin.Type, spin.Name));
        Assert.False(spin.Built);

        loaded.Add("Spin");
        Assert.True(spin.Built);
    }

    /// <summary>Open opens the file by its whole path, as a double-click on its row does.</summary>
    [Fact]
    public void OpenOpensTheFile()
    {
        string path = Written("struct Spin { }");
        List<string> opened = [];
        var script = new ScriptViewModel("scripts/Spin.cs", path, null, opened.Add);

        script.Open.Execute(null);

        Assert.Equal([path], opened);
        Assert.Equal("Spin.cs", script.Name);
        Assert.Equal("script", script.Kind);
    }
}
