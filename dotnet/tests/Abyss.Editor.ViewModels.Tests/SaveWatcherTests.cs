using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The files the editor imports, watched for being saved over in place, which the project's watcher,
/// hearing names alone, does not hear.
/// </summary>
public sealed class SaveWatcherTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-save-watcher-{Guid.NewGuid():N}");

    public SaveWatcherTests() => Directory.CreateDirectory(_folder);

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

    /// <summary>
    /// An image and a sound there already, each written again where it is, as a paint program saves over the file
    /// it opened, are heard, once each, by their paths; a file of a kind not imported is not.
    /// </summary>
    [Fact]
    public async Task AnImportedFileSavedOverInPlaceIsHeard()
    {
        string In(string path) => Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(In("textures"));
        Directory.CreateDirectory(In("sounds"));
        File.WriteAllBytes(In("textures/stone.png"), [1, 2, 3]);
        File.WriteAllBytes(In("sounds/hit.wav"), [4, 5, 6]);
        File.WriteAllText(In("notes.txt"), "notes");

        using var watcher = new SaveWatcher(_folder, SaveWatcher.ImportedFiles);
        Assert.True(watcher.Watching);

        File.WriteAllBytes(In("textures/stone.png"), [7, 8, 9, 10]);
        File.WriteAllBytes(In("sounds/hit.wav"), [11, 12]);
        File.WriteAllText(In("notes.txt"), "notes, again");

        IReadOnlyList<string> heard = [];
        for (int attempt = 0; attempt < 100 && heard.Count < 2; attempt++)
        {
            await Task.Delay(50);
            heard = [.. heard, .. watcher.Due()];
        }

        Assert.Equal(["sounds/hit.wav", "textures/stone.png"], heard.Order(StringComparer.Ordinal));
        await Task.Delay(ProjectWatcher.Quiet * 2);
        Assert.Empty(watcher.Due());
    }

    /// <summary>
    /// What is watched is every kind the editor imports - each image, model and sound its importers take - the
    /// files a model reads beside it, a glTF's buffers and an OBJ's material library, and a video, whose sound
    /// tracks are read again into its sidecar; nothing it writes itself.
    /// </summary>
    [Fact]
    public void TheImportedFilesAreEveryKindTheEditorImports()
    {
        string[] kinds = [.. TextureImporter.Extensions, .. ModelImporter.Extensions, ".bin", ".mtl", .. AudioImport.Extensions, .. VideoFiles.Extensions];
        Assert.Equal(kinds.Select(kind => "*" + kind).Order(StringComparer.Ordinal), SaveWatcher.ImportedFiles.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("*" + AssetDatabase.Sidecar, SaveWatcher.ImportedFiles);
    }
}
