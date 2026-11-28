using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// The file open on its own, for the editor - a UI document, a prefab, or a model's prefab: opened in
/// place of the open scene, which is set aside, written to its file, and closed, the scene given back.
/// What asks about changes first, and says what came of each, is the editor's; see <see cref="Program"/>.
/// </summary>
/// <param name="editor">What the interface shows.</param>
/// <param name="scene">The open scene, and the document's draft beside it.</param>
/// <param name="world">The world both are in.</param>
internal sealed class Documents(EditorViewModel editor, Scene scene, World world)
{
    /// <summary>
    /// Opens the document at <paramref name="path"/> under <paramref name="assetRoot"/> on its own:
    /// its elements built into a draft scene, which the hierarchy lists alone and the Scene panel
    /// draws; the open scene set aside with its changes and its history.
    /// </summary>
    /// <exception cref="SceneFormatException">The file is not a document this build reads.</exception>
    /// <exception cref="InvalidOperationException">A document is open already.</exception>
    public void Open(string assetRoot, string path)
    {
        string setAside = editor.OpenSceneName;
        (SceneId made, string? named) = scene.OpenDocument(Path.Combine(assetRoot, path.Replace('/', Path.DirectorySeparatorChar)));
        editor.EnterStage(new DocumentStage(path, made) { Class = named, SetAside = setAside });
        editor.OpenScene = made;
        editor.SceneUnsaved = false;
    }

    /// <summary>
    /// Opens the prefab at <paramref name="path"/> under the asset root on its own - a <c>.prefab</c>,
    /// to be edited, or a model, whose prefab is looked at - its entities built into a scene of their
    /// own, which the hierarchy lists alone and the Scene panel draws, framed; the open scene set aside
    /// with its changes and its history, a draft meanwhile.
    /// </summary>
    /// <param name="path">The prefab or the model, under the asset root.</param>
    /// <param name="model">Whether it is a model, whose prefab its import makes and nothing here changes.</param>
    /// <exception cref="InvalidOperationException">A file is open on its own already, or the prefab could not be read.</exception>
    public void OpenPrefab(string path, bool model)
    {
        string setAside = editor.OpenSceneName;
        SceneId made = scene.OpenPrefab(path);
        editor.EnterStage(new DocumentStage(path, made)
        {
            Kind = model ? StageKind.Model : StageKind.Prefab,
            SetAside = setAside,
        });
        editor.OpenScene = made;
        editor.SceneUnsaved = false;
    }

    /// <summary>
    /// Writes the file open on its own to its file: a UI document, its class kept, with what shows it
    /// built again from what was written - the previews of it, or, while the game plays, the game's
    /// own; a prefab, which the scene's instances of it follow once its file is heard of.
    /// </summary>
    /// <exception cref="InvalidOperationException">No file is open, or what is open is a model's prefab, which is never written.</exception>
    public SceneCapture Save(string assetRoot)
    {
        DocumentStage open = editor.Stage ?? throw new InvalidOperationException("no document is open");
        if (open.ReadOnly)
        {
            throw new InvalidOperationException($"{open.Name} is a model, whose prefab its import makes");
        }

        string file = Path.Combine(assetRoot, open.Path.Replace('/', Path.DirectorySeparatorChar));
        SceneCapture captured = open.IsUi ? scene.SaveDocument(file, open.Class) : scene.SavePrefab(file);
        editor.History.Saved();
        Written = (open.Path, File.GetLastWriteTimeUtc(file));
        if (open.IsUi)
        {
            ShowAgain(open.Path);
        }

        return captured;
    }

    /// <summary>
    /// The document last written here, by its path under the assets, and when: what the editor's
    /// watch of the documents' files hears of it is what it did itself, and shown again already.
    /// </summary>
    public (string Path, DateTime When)? Written { get; private set; }

    /// <summary>
    /// Has what shows the document at <paramref name="path"/> under the assets built again from its
    /// file as it is now - read again, from a source that has not kept it - while the game plays or
    /// not; the others left as they are.
    /// </summary>
    public void ShowAgain(string path)
    {
        world.SceneLoader.Prefabs = new PrefabFolder(Scene.Assets);
        if (Scene.Assets.IdOf(path) is { Known: true } id)
        {
            world.Ui.ShowAgain(id);
        }
        else
        {
            world.Ui.ShowAgain();
        }
    }

    /// <summary>
    /// Closes the file open on its own, without a question, and gives back the scene it set aside:
    /// listed and drawn again, its history and its changes as they were. Nothing while none is open.
    /// </summary>
    public void Close()
    {
        scene.CloseDocument();
        editor.LeaveStage();
        editor.OpenScene = scene.Id;
        editor.SceneUnsaved = editor.History.Unsaved;
    }
}
