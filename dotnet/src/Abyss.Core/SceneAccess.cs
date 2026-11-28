using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>What a scene loaded while a game plays does to the scenes there are already.</summary>
public enum SceneMode
{
    /// <summary>Every other scene is unloaded once this one is shown; what is in no scene stays.</summary>
    Single,

    /// <summary>The scenes there are stay, and this one is shown beside them.</summary>
    Additive,
}

/// <summary>
/// How a scene comes in once all of it is built, and how it goes when it is unloaded: in one frame,
/// or over several.
/// </summary>
/// <remarks>
/// Showing a scene touches each entity once, as switching each on would, about a millisecond per ten
/// thousand on a fast machine; hiding costs a little less. All at once suits most scenes; one big
/// enough to be felt can come and go over several frames.
/// </remarks>
public enum ScenePace
{
    /// <summary>
    /// In one frame. Loaded, nothing of it is seen before and all of it after; unloaded, all of it is
    /// hidden at once, and then despawned a slice at a time.
    /// </summary>
    AtOnce,

    /// <summary>
    /// Over several frames, as many entities a frame as the loader's budget allows: for a scene big
    /// enough to be felt, behind a loading screen or out of view. Loaded, it comes in in file order, never
    /// a child before its parent, and is loading until all of it is shown. Unloaded, nothing is hidden
    /// first: it is despawned from the end, children first, and what remains is still seen until it goes.
    /// To hide it at once, set <c>Visibility</c> to <c>Hidden</c> on its root entities and let it go
    /// gradually behind that.
    /// </summary>
    Gradual,
}

/// <summary>Where a scene is in being loaded and unloaded.</summary>
public enum SceneState
{
    /// <summary>No scene: one gone, or an id that never was one.</summary>
    None,

    /// <summary>Being read and built; nothing of it is seen yet.</summary>
    Loading,

    /// <summary>Built, and held until the game lets it be shown; nothing of it is seen yet.</summary>
    Ready,

    /// <summary>Shown: everything in it is seen, but what it switched off itself.</summary>
    Active,

    /// <summary>Being despawned a slice at a time: hidden first, unless it goes gradually.</summary>
    Unloading,
}

/// <summary>
/// The world's scenes, to load and unload while a system runs: <see cref="SystemContext.Scenes"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Asked now, done between frames.</b> A scene is loaded and unloaded a slice at a time, by the
/// world's <see cref="SceneLoader"/>, on the thread that runs the frame — so asking is safe from
/// systems running in parallel, and a scene asked for is told back at once, before any of it is
/// read:
/// </para>
/// <code>
/// SceneId level = context.Scenes.Load(Addresses.Scenes.Level);          // the others go when it is shown
/// SceneId moons = context.Scenes.Load(Addresses.Scenes.Moons, SceneMode.Additive);
/// SceneId city = context.Scenes.Load(Addresses.Scenes.City, pace: ScenePace.Gradual); // shown over frames
/// if (context.Scenes.StateOf(moons) == SceneState.Active) { ... }
/// context.Scenes.Unload(moons);
/// context.Scenes.Unload(city, ScenePace.Gradual);                       // despawned over frames, never hidden
/// </code>
/// <para>
/// A scene held (<c>hold: true</c>) waits, built, until <see cref="Activate"/>, for a game that shows
/// a loading screen until the player presses on.
/// </para>
/// </remarks>
public readonly struct SceneAccess
{
    private readonly World _world;

    internal SceneAccess(World world) => _world = world;

    /// <summary>Starts loading a scene by its key — <c>Addresses.Scenes.Level</c> — found by its identity wherever it is, then by its address, and says which it is; see <see cref="SceneLoader.Load(SceneAddress, SceneMode, bool, ScenePace)"/>.</summary>
    /// <param name="scene">The key the build wrote for an addressable scene.</param>
    /// <param name="mode">Whether the other scenes go once it is shown, or stay.</param>
    /// <param name="hold">Whether to hold it, built, until <see cref="Activate"/>.</param>
    /// <param name="pace">Whether it is shown all at once, or over several frames, a few entities at a time.</param>
    public SceneId Load(
        SceneAddress scene,
        SceneMode mode = SceneMode.Single,
        bool hold = false,
        ScenePace pace = ScenePace.AtOnce) =>
        _world.SceneLoader.Load(scene, mode, hold, pace);

    /// <summary>Starts loading the scene a component names — a door's next level — found by its identity wherever it is, and says which it is; see <see cref="SceneLoader.Load(SceneRef, SceneMode, bool, ScenePace)"/>.</summary>
    /// <param name="scene">What the component holds: a scene's identity.</param>
    /// <param name="mode">Whether the other scenes go once it is shown, or stay.</param>
    /// <param name="hold">Whether to hold it, built, until <see cref="Activate"/>.</param>
    /// <param name="pace">Whether it is shown all at once, or over several frames, a few entities at a time.</param>
    /// <exception cref="ArgumentException">It names no scene.</exception>
    public SceneId Load(
        SceneRef scene,
        SceneMode mode = SceneMode.Single,
        bool hold = false,
        ScenePace pace = ScenePace.AtOnce) =>
        _world.SceneLoader.Load(scene, mode, hold, pace);

    /// <summary>Lets a scene held ready be shown.</summary>
    public void Activate(SceneId scene) => _world.SceneLoader.Activate(scene);

    /// <summary>Starts unloading a scene: hidden at once and despawned a slice at a time, or despawned gradually and never hidden.</summary>
    /// <param name="scene">The scene to unload.</param>
    /// <param name="pace">Whether it is hidden all at once first, or simply despawned over several frames.</param>
    public void Unload(SceneId scene, ScenePace pace = ScenePace.AtOnce) => _world.SceneLoader.Unload(scene, pace);

    /// <summary>Where a scene is: loading, held ready, shown, unloading, or none.</summary>
    public SceneState StateOf(SceneId scene) => _world.SceneLoader.StateOf(scene);

    /// <summary>How far a scene's load has got, from nothing to all of it.</summary>
    public float ProgressOf(SceneId scene) => _world.SceneLoader.ProgressOf(scene);
}
