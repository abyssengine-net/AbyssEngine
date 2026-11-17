using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Text files in the editor: a <c>.txt</c> or a <c>.md</c> of the project's, found by its kind, opened in
/// the system's program for it, and inspected with its text under Import As; a license applied there
/// written into its sidecar, and Revert putting the controls back.
/// </summary>
public sealed class TextFileTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-text-files-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public TextFileTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "fonts", "Bytesized"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.WriteAllText(Path.Combine(Assets, "fonts", "Bytesized", "OFL.txt"), "Copyright 2026 The Bytesized Authors\nSIL Open Font License, Version 1.1\n");
        File.WriteAllText(Path.Combine(Assets, "notes.md"), "# Notes\n");
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private EditorViewModel Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        return editor;
    }

    private static TextFileViewModel Picked(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/" + path[..path.LastIndexOf('/')])!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + path);
        return Assert.IsType<TextFileViewModel>(project.Inspected);
    }

    /// <summary>
    /// A <c>.txt</c> in the project is a text file: its kind, its search names, drawn plainly, opened
    /// in the system's program for it, and inspected as one, imported as nothing, with its text.
    /// </summary>
    [Fact]
    public void ATextFileIsInspectedWithItsText()
    {
        EditorViewModel editor = Editor();
        TextFileViewModel inspected = Picked(editor, "fonts/Bytesized/OFL.txt");

        AssetEntryViewModel entry = editor.Project.Entries.Single(each => each.Path == "assets/fonts/Bytesized/OFL.txt");
        Assert.Equal(AssetFlavor.Text, entry.Flavor);
        Assert.True(entry.IsText);
        Assert.True(entry.Usable);
        Assert.True(entry.OpensOutside);
        Assert.False(entry.Loadable);
        Assert.Equal(["Text", "TextAsset"], entry.Kinds);

        Assert.Equal("Text", inspected.Kind);
        Assert.Null(inspected.Address);
        Assert.NotEmpty(inspected.Identity);
        Assert.Equal(TextImportAs.None, inspected.ImportAs);
        Assert.False(inspected.IsLicense);
        Assert.Equal("Bytesized", inspected.CoversByDefault);
        Assert.Equal(["Copyright 2026 The Bytesized Authors", "SIL Open Font License, Version 1.1"], inspected.Text.Lines.Where(line => line.Length > 0));
        Assert.Equal(["None", "License"], TextFileViewModel.Imports.Select(TextFileViewModel.NameOf));

        editor.Project.Search = "t:textasset ofl";
        Assert.Equal(["assets/fonts/Bytesized/OFL.txt"], editor.Project.Contents.Select(each => each.Path));
        editor.Project.Search = "t:text";
        Assert.Equal(["assets/fonts/Bytesized/OFL.txt", "assets/notes.md"], editor.Project.Contents.Select(each => each.Path).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// License chosen is a change, which Revert puts back and Apply writes into the sidecar with what
    /// was typed; None again writes nothing but the identity.
    /// </summary>
    [Fact]
    public void ALicenseAppliedIsWrittenAndRevertedBefore()
    {
        EditorViewModel editor = Editor();
        TextFileViewModel inspected = Picked(editor, "fonts/Bytesized/OFL.txt");
        Assert.False(inspected.Changed);
        Assert.False(inspected.Apply.CanExecute(null));

        inspected.ImportAs = TextImportAs.License;
        Assert.True(inspected.Changed);
        Assert.True(inspected.IsLicense);
        inspected.Revert.Execute(null);
        Assert.False(inspected.Changed);
        Assert.Equal(TextImportAs.None, inspected.ImportAs);

        inspected.ImportAs = TextImportAs.License;
        inspected.License = " OFL-1.1 ";
        inspected.Url = "https://example.net/bytesized";
        Assert.True(inspected.Apply.CanExecute(null));
        inspected.Apply.Execute(null);
        Assert.False(inspected.Changed);
        Assert.Empty(inspected.Note);
        Assert.Equal("OFL-1.1", inspected.License);

        var written = new TextImport(TextImportAs.License, string.Empty, "OFL-1.1", "https://example.net/bytesized");
        Assert.Equal(written, AssetDatabase.Open(Assets).TextImportOf("fonts/Bytesized/OFL.txt"));
        Assert.Equal(written, Picked(editor, "fonts/Bytesized/OFL.txt").Import);

        TextFileViewModel again = Picked(editor, "fonts/Bytesized/OFL.txt");
        again.ImportAs = TextImportAs.None;
        Assert.Equal(TextImport.Default, again.Import);
        again.Apply.Execute(null);
        Assert.Empty(AssetDatabase.Open(Assets).Licenses);
        Assert.DoesNotContain("import", File.ReadAllText(Path.Combine(Assets, "fonts", "Bytesized", "OFL.txt") + AssetDatabase.Sidecar), StringComparison.Ordinal);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
