namespace Abyss.Core.Scenes;

/// <summary>
/// A prefab opened to be edited on its own, or a model's to be looked at: built from its file into a
/// scene of its own while the scene that was open is set aside as a draft, written back to its file
/// from there, and closed, the scene given back.
/// </summary>
/// <remarks>
/// <para>
/// <b>Built as a scene is</b>, by the same pieces (<see cref="SceneFile.Apply(World, SceneDocument, SceneId, AssetDatabase, IPrefabSource)"/>):
/// its own entities as its file says them, and an instance of each prefab it holds, so what is
/// written back is the file it was, its instances references still.
/// </para>
/// <para>
/// <b>The scene set aside is a draft meanwhile</b> (<see cref="World.SetSceneDraft"/>): still loaded,
/// with its changes, but drawn, picked and met by no system, so the prefab's entities are all there
/// is to see. Its instances of the prefab are brought up to date as any are once its file is written.
/// </para>
/// </remarks>
public static class PrefabStage
{
    /// <summary>
    /// Builds the prefab at <paramref name="path"/> under the asset root — a <c>.prefab</c>, or a
    /// model, whose prefab its import made — into a new scene named as its file, and makes
    /// <paramref name="setAside"/> a draft.
    /// </summary>
    /// <param name="world">The world to build it in.</param>
    /// <param name="path">The prefab or the model, under the asset root.</param>
    /// <param name="database">What every file under the asset root is called, its root where the prefab is.</param>
    /// <param name="prefabs">Where the prefabs it holds instances of are read.</param>
    /// <param name="setAside">The scene that was open, a draft until <see cref="Close"/>.</param>
    /// <returns>The scene its entities are in.</returns>
    /// <exception cref="InvalidOperationException">The prefab could not be read: not in the project, not imported, or not a prefab this build reads.</exception>
    public static SceneId Open(World world, string path, AssetDatabase database, IPrefabSource prefabs, SceneId setAside)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(prefabs);

        // Read apart from what it holds, which is read through the source its instances are built of.
        SceneDocument document = new PrefabFolder(database).Open(database.IdOf(path), path, out string why)
            ?? throw new InvalidOperationException(why);

        string file = database.Root.Length > 0 ? Path.Combine(database.Root, path.Replace('/', Path.DirectorySeparatorChar)) : path;
        SceneId scene = world.CreateScene(Path.GetFileName(path), file);
        try
        {
            SceneFile.Apply(world, document, scene, database, prefabs);
        }
        catch
        {
            world.UnloadScene(scene);
            throw;
        }

        world.SetSceneDraft(setAside, true);
        return scene;
    }

    /// <summary>Writes the prefab open in <paramref name="scene"/> to <paramref name="path"/>, as a scene is written.</summary>
    /// <param name="world">The world it is in.</param>
    /// <param name="scene">The scene its entities are in.</param>
    /// <param name="path">Where to write, on the ordinary filesystem.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="prefabs">Each prefab it holds, as its instances were built of it.</param>
    /// <param name="writing">How the project writes its scenes, which its prefabs are written as.</param>
    /// <returns>What was written.</returns>
    public static SceneCapture Save(World world, SceneId scene, string path, AssetDatabase database, IPrefabSource prefabs, SceneWriting writing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(path);

        SceneCapture captured = SceneFile.Save(world, SceneFile.EntitiesIn(world, scene), path, database, prefabs, writing);
        world.SceneSavedAs(scene, Path.GetFileName(path), path);
        return captured;
    }

    /// <summary>Takes the prefab open in <paramref name="scene"/> out of the world, and makes <paramref name="setAside"/> a scene again.</summary>
    public static void Close(World world, SceneId scene, SceneId setAside)
    {
        ArgumentNullException.ThrowIfNull(world);
        world.UnloadScene(scene);
        world.SetSceneDraft(setAside, false);
    }
}
