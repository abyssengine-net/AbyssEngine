using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>
/// A UI document opened to be edited: built from its file into a draft scene, which an editor lists
/// and edits as it does a scene's entities, and written back to its file from there.
/// </summary>
/// <remarks>
/// <para>
/// <b>Built as a scene is</b>, by the same pieces (<see cref="SceneFile.Apply(World, SceneDocument, SceneId, AssetDatabase, IPrefabSource)"/>),
/// into a scene made a draft before anything is put in it, so no element is ever seen by a query —
/// not even for the frame it is built in. See <see cref="World.SetSceneDraft"/>.
/// </para>
/// <para>
/// <b>Written as a scene is, its class kept.</b> What the scene's writer captures is the elements
/// as they are; the class the build makes of the document is the file's, not an element's, so it is
/// carried from the file opened to the file written.
/// </para>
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
