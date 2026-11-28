using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>
/// Brings a ring of moons in over the orbits, and takes it away again, every few seconds while the
/// game plays: <c>scenes/moons.scene</c>, a scene of its own beside the one the game opened.
/// </summary>
/// <remarks>
/// <para>
/// <b>A flow</b>: one async method, which says the whole of it in order - wait, load the moons and
/// wait for them, wait, unload them and wait for them to go - where a system would keep a clock and
/// a scene in a resource and ask every frame how far it had got. What follows each await comes back
/// between frames, on the engine thread, where the world is the flow's own; Stop ends it wherever it
/// is waiting, and nothing of it runs after.
/// </para>
/// <para>
/// Loaded beside what is there (<see cref="SceneMode.Additive"/>): the file is read off the frame and
/// the moons built a slice at a time, and none of them is seen until all of them are there. Unloaded
/// the same way: all of them gone at once, and despawned over the frames after.
/// </para>
/// </remarks>
public static class Moons
{
    /// <summary>How long the moons stay, and how long they stay away, in seconds.</summary>
    public const float Every = 4f;

    /// <summary>Adds it to a schedule.</summary>
    public static void Add(Schedule schedule) =>
        schedule.AddFlow("Moons", static async flow =>
        {
            while (true)
            {
                await flow.Seconds(Every);
                SceneId moons = flow.World.SceneLoader.Load(Addresses.Scenes.Moons, SceneMode.Additive);
                await flow.Loaded(moons);

                await flow.Seconds(Every);
                flow.World.SceneLoader.Unload(moons);
                await flow.Unloaded(moons);
            }
        });
}
