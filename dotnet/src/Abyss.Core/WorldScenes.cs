using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>The scenes in a world: making one, finding what is in it, and unloading it.</summary>
/// <remarks>
/// <para>
/// <b>A scene is an entity</b>, called what its file is called and knowing the file, and each
/// entity in it says which scene it is in. The engine keeps every scene's list of what is in it
/// from those marks, as it keeps a parent's children, so an entity a system spawns into a scene is
/// in it and one that dies is not, and nobody keeps a list that could be wrong.
/// </para>
/// <para>
/// What goes into a scene goes there by command, since it changes the entity:
/// <see cref="CommandBuffer.Spawn(Archetype, int, SceneId)"/>,
/// <see cref="CommandBuffer.MoveToScene(ulong, SceneId)"/> and
/// <see cref="CommandBuffer.LeaveScene(ulong)"/>. What is spawned without a scene is in none, and
/// no unload takes it.
/// </para>
/// </remarks>
public sealed unsafe partial class World
{
    /// <summary>How many scenes are asked for before asking how many there are.</summary>
    private const int FirstScenes = 16;

    /// <summary>
    /// What a scene's file said of each instance whose prefab could not be built when it was loaded, by
    /// the instance's id in the file: a capture writes it back as it was, the prefab not there to say it
    /// from; an instance built again from its prefab takes its own back out. See
    /// <see cref="Scenes.UnbuiltInstance"/>.
    /// </summary>
    internal Dictionary<ulong, Scenes.UnbuiltInstance> UnbuiltInstances { get; } = [];

    /// <summary>Makes a scene with nothing in it, called <c>Untitled</c>, from no file.</summary>
    public SceneId CreateScene() => CreateScene("Untitled", string.Empty);

    /// <summary>Makes a scene with nothing in it.</summary>
    /// <param name="name">What it is called: its file's name, as the hierarchy shows it.</param>
    /// <param name="path">The file it is read from or will be written to; empty for none.</param>
    public SceneId CreateScene(string name, string path)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfDisposed();

        ulong scene;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_create(_handle, name, path, &scene),
            nameof(AbyssFfi.abyss_scene_create));

        RefreshVersion();
        return new SceneId(scene);
    }

    /// <summary>
    /// The scene an entity is in: <see cref="SceneId.None"/> for one in none, and for one that has
    /// gone, since the caller did not choose when it died.
    /// </summary>
    public SceneId SceneOf(ulong entity)
    {
        ThrowIfDisposed();

        ulong scene;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_of(_handle, entity, &scene),
            nameof(AbyssFfi.abyss_scene_of));

        return new SceneId(scene);
    }

    /// <summary>Every scene there is, in the order they were made.</summary>
    public SceneId[] Scenes()
    {
        ThrowIfDisposed();

        Span<ulong> first = stackalloc ulong[FirstScenes];
        uint written;
        uint total;
        fixed (ulong* buffer = first)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_scenes(_handle, buffer, FirstScenes, &written, &total),
                nameof(AbyssFfi.abyss_scenes));
        }

        if (total > FirstScenes)
        {
            var all = new ulong[total];
            fixed (ulong* buffer = all)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_scenes(_handle, buffer, total, &written, &total),
                    nameof(AbyssFfi.abyss_scenes));
            }

            first = all;
        }

        var scenes = new SceneId[written];
        for (int i = 0; i < scenes.Length; i++)
        {
            scenes[i] = new SceneId(first[i]);
        }

        return scenes;
    }

    /// <summary>Everything in a scene, children included, in the order each joined it, or in tree order once <see cref="SortSceneByTree"/> has put it so.</summary>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    public ulong[] EntitiesIn(SceneId scene)
    {
        ThrowIfDisposed();

        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_entities(_handle, scene.Value, null, 0, &written, &total),
            nameof(AbyssFfi.abyss_scene_entities));

        var entities = new ulong[total];
        fixed (ulong* buffer = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_scene_entities(_handle, scene.Value, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_scene_entities));
        }

        return written == entities.Length ? entities : entities[..(int)written];
    }

    /// <summary>What a scene is called: its file's name, or <c>Untitled</c> for one never saved.</summary>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    public string SceneName(SceneId scene)
    {
        // Its path is asked first for what it refuses: an entity that is not a scene has a name
        // too, and a name alone would not say it is not one.
        _ = ScenePath(scene);
        return EntityName(scene.Value) ?? string.Empty;
    }

    /// <summary>The file a scene was read from or last written to; empty for one never saved.</summary>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    public string ScenePath(SceneId scene)
    {
        ThrowIfDisposed();

        uint needed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_path(_handle, scene.Value, null, 0, &needed),
            nameof(AbyssFfi.abyss_scene_path));

        if (needed <= 1)
        {
            return string.Empty;
        }

        var bytes = new byte[needed];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_scene_path(_handle, scene.Value, buffer, needed, &needed),
                nameof(AbyssFfi.abyss_scene_path));
        }

        return Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1);
    }

    /// <summary>Says a scene was written to <paramref name="path"/>, and calls it <paramref name="name"/> from now on.</summary>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    public void SceneSavedAs(SceneId scene, string name, string path)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_saved_as(_handle, scene.Value, name, path),
            nameof(AbyssFfi.abyss_scene_saved_as));

        RefreshVersion();
    }

    /// <summary>
    /// Unloads a scene: despawns it, and with it everything in it, children included.
    /// </summary>
    /// <returns>How many entities were in it.</returns>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    public int UnloadScene(SceneId scene)
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_unload(_handle, scene.Value, &count),
            nameof(AbyssFfi.abyss_scene_unload));

        RefreshVersion();
        return (int)count;
    }

    /// <summary>Whether a scene is loading: everything in it left out of every query until it is shown.</summary>
    /// <remarks>
    /// <see cref="Scenes.SceneLoader"/> loads a scene this way, a slice at a time, and shows it all
    /// at once when it is built; see <see cref="SetSceneLoading"/>.
    /// </remarks>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    public bool IsSceneLoading(SceneId scene)
    {
        ThrowIfDisposed();

        uint loading;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_is_loading(_handle, scene.Value, &loading),
            nameof(AbyssFfi.abyss_scene_is_loading));

        return loading != 0;
    }

    /// <summary>Switches a scene to loading, or shows it: everything in it at once.</summary>
    /// <remarks>
    /// <para>
    /// <b>Loading</b>, everything in the scene is left out of every query - a game's systems, Bevy's
    /// and the renderer's - as an entity switched off is, and so is whatever is put in it after:
    /// spawned into it, moved into it or put under something in it. <b>Shown</b>, the loader's
    /// marker comes off everything in it, and only that: what the scene switched off itself stays
    /// off.
    /// </para>
    /// <para>
    /// The loader's to call (<see cref="Scenes.SceneLoader"/>), which builds a scene loading and
    /// shows it when it is built, and switches one back before it despawns it a slice at a time.
    /// </para>
    /// </remarks>
    /// <returns>How many entities are in the scene.</returns>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    public int SetSceneLoading(SceneId scene, bool loading)
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_set_loading(_handle, scene.Value, loading ? 1u : 0u, &count),
            nameof(AbyssFfi.abyss_scene_set_loading));

        RefreshVersion();
        return (int)count;
    }

    /// <summary>
    /// Shows some entities of a loading scene ahead of the rest of it, which stays loading, and with
    /// each whatever above it is still loading, so that nothing shows under something hidden: what
    /// <see cref="ScenePace.Gradual"/> shows a scene with, a few a piece. What is gone or shown
    /// already is passed over. The loader's alone, so a scene is never left half shown by anybody
    /// else.
    /// </summary>
    /// <returns>How many were shown.</returns>
    internal int ShowSceneEntities(ReadOnlySpan<ulong> entities)
    {
        ThrowIfDisposed();

        uint count;
        fixed (ulong* first = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_scene_show(_handle, first, (uint)entities.Length, &count),
                nameof(AbyssFfi.abyss_scene_show));
        }

        RefreshVersion();
        return (int)count;
    }

    /// <summary>
    /// Puts a scene's list of what is in it - what <see cref="EntitiesIn"/> gives - in tree order:
    /// each entity before everything under it, the entities with no parent in their order. Read
    /// backwards, that is everything under an entity before it, and each off the end of its
    /// scene's list and its parent's, which is where taking one away costs nothing.
    /// </summary>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    internal void SortSceneByTree(SceneId scene)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_sort_by_tree(_handle, scene.Value),
            nameof(AbyssFfi.abyss_scene_sort_by_tree));
    }

    /// <summary>Reserves an entity for a scene to be made at later; see <see cref="CreateSceneAt"/>.</summary>
    /// <remarks>Safe from systems running in parallel, as a spawn's reservation is.</remarks>
    internal SceneId ReserveScene()
    {
        Span<ulong> reserved = stackalloc ulong[1];
        ReserveEntities(reserved);
        return new SceneId(reserved[0]);
    }

    /// <summary>Makes a scene at an entity reserved for it, loading or not.</summary>
    /// <exception cref="AbyssException">The id was not reserved, or something is there already.</exception>
    internal void CreateSceneAt(SceneId scene, string name, string path, bool loading)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_create_at(_handle, scene.Value, name, path, loading ? 1u : 0u),
            nameof(AbyssFfi.abyss_scene_create_at));

        RefreshVersion();
    }
}
