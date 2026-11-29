using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>
/// A UI document opened for editing: built from its file into a draft scene, which an editor lists
/// and edits like a scene's entities, and written back to its file from there.
/// </summary>
/// <remarks>
/// It is built as a scene is, by the same steps
/// (<see cref="SceneFile.Apply(World, SceneDocument, SceneId, AssetDatabase, IPrefabSource)"/>), into a
/// scene made a draft before anything goes in, so no element is ever seen by a query, even in the
/// frame it is built (<see cref="World.SetSceneDraft"/>). It is written as a scene is, keeping its
/// class: the scene writer captures the elements as they are, but the class the build makes of the
/// document belongs to the file, not to an element, so it is carried from the opened file to the
/// written one.
/// </remarks>
public static class UiDocumentDraft
{
    /// <summary>
    /// Builds the document at <paramref name="path"/> into a new draft scene, named as its file is.
    /// </summary>
    /// <param name="world">The world to build it in.</param>
    /// <param name="path">The document, on the ordinary filesystem.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs it instances come from.</param>
    /// <returns>The scene it was built into, and the class its file names.</returns>
    /// <exception cref="SceneFormatException">The file is not a document this build reads.</exception>
    public static (SceneId Scene, string? Class) Open(World world, string path, AssetDatabase database, IPrefabSource prefabs)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(path);

        SceneDocument document;
        using (FileStream file = File.OpenRead(path))
        {
            document = SceneJson.Read(file);
        }

        SceneId scene = world.CreateScene(Path.GetFileName(path), path);
        world.SetSceneDraft(scene, true);
        SceneFile.Apply(world, document, scene, database, prefabs);
        return (scene, document.UiClass);
    }

    /// <summary>
    /// Writes the draft scene <paramref name="scene"/> to <paramref name="path"/> as a UI document of
    /// the class <paramref name="uiClass"/>.
    /// </summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="scene">The draft scene.</param>
    /// <param name="path">Where to write, on the ordinary filesystem.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Where the prefabs it instances come from.</param>
    /// <param name="writing">Whether every field is written, as the project writes its scenes.</param>
    /// <param name="uiClass">The class the build makes of it; null for none.</param>
    /// <returns>What was written.</returns>
    public static SceneCapture Save(
        World world,
        SceneId scene,
        string path,
        AssetDatabase database,
        IPrefabSource prefabs,
        SceneWriting writing,
        string? uiClass)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(path);

        SceneCapture captured = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), database, prefabs, writing);
        captured.Document.UiClass = uiClass;
        using (FileStream file = File.Create(path))
        {
            SceneJson.Write(captured.Document, file);
        }

        world.SceneSavedAs(scene, Path.GetFileName(path), path);
        return captured;
    }
}
