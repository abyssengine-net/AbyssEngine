using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>How fast a pyramid made by <see cref="Rain"/> falls, and how far it has to go.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Falling
{
    /// <summary>How fast it falls, in meters a second.</summary>
    [Range(0f, 20f)]
    public float Speed;

    /// <summary>How fast it turns as it falls, in radians a second.</summary>
    [Range(0f, 10f)]
    public float Spin;
}

/// <summary>The prefab <see cref="Rain"/> makes pyramids of, and how long since it made the last.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct RainClock
{
    /// <summary>Seconds since the last pyramid.</summary>
    public float Since;

    /// <summary>The pyramid's prefab, as <see cref="PrefabId.Value"/>; zero before it is loaded.</summary>
    public ulong Prefab;
}

/// <summary>
/// Pyramids falling through the orbits while the game plays: the pyramid model's prefab loaded once,
/// an instance of it made every so often above the scene, given a <see cref="Falling"/> and
/// despawned - all of it - once it has fallen through the floor.
/// </summary>
/// <remarks>
/// <para>
/// <b>A prefab is loaded once</b> with <see cref="AssetAccess.LoadPrefab(PrefabAddress)"/> - a model's, which
/// its import made, by the address its inspector gives it - and kept in a resource as its id. <see cref="CommandBuffer.Instantiate"/> makes an
/// instance where it is recorded, so the <see cref="Falling"/> recorded after it reaches the
/// instance's top; despawning the top despawns the rest of it.
/// </para>
/// <para>
/// What the prefab is drawn with stays while it is loaded and while a pyramid of it falls; Stop takes
/// the pyramids away and forgets the load, as it does everything the game made.
/// </para>
/// </remarks>
public static class Rain
{
    /// <summary>
    /// What the pyramids are made of: the model the scene's pyramids are instances of, by its key,
    /// which finds it wherever it is moved.
    /// </summary>
    public static PrefabAddress Prefab => Addresses.Pyramid;

    /// <summary>How often a pyramid comes, in seconds.</summary>
    public const float Every = 0.5f;

    /// <summary>How high a pyramid starts, and how low it goes before it is despawned, in meters.</summary>
    private const float Top = 9f;
    private const float Floor = -3f;

    /// <summary>Adds it to a schedule: one system making the pyramids, and one making them fall.</summary>
    public static void Add(Schedule schedule, ComponentType<Transform> transform, ComponentType<Falling> falling)
    {
        World world = schedule.World;
        ResourceType<RainClock> clock = world.RegisterResource<RainClock>();
        world.InsertResource(clock);
        Archetype fall = world.CreateArchetype(falling.Id);

        schedule.Add("Rain", [], default, [clock.Write()], context =>
        {
            ref RainClock rain = ref context.ResourceMut<RainClock>(0).Value;
            var prefab = new PrefabId(rain.Prefab);
            if (prefab.IsNone)
            {
                rain.Prefab = context.Assets.LoadPrefab(Prefab).Value;
                return;
            }

            rain.Since += context.DeltaTime;
            if (rain.Since < Every || context.Assets.StateOf(prefab) != AssetState.Loaded)
            {
                return;
            }

            rain.Since = 0f;
            var where = new Vector3((Random.Shared.NextSingle() * 12f) - 6f, Top, (Random.Shared.NextSingle() * 12f) - 6f);
            ulong pyramid = context.Commands.Instantiate(prefab, where, Quaternion.Identity);

            ComponentBatch given = context.Commands.AddComponents(fall, [pyramid]);
            given.GetSpan<Falling>(0)[0] = new Falling { Speed = 2f + (Random.Shared.NextSingle() * 3f), Spin = Random.Shared.NextSingle() * 4f };
        }, structural: StructuralAccess.Using(fall).AndInstantiate);

        schedule.Add("Fall", [transform.Write(), falling.Read()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                ReadOnlySpan<Falling> falls = chunk.GetReadOnlySpan<Falling>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;

                for (int at = 0; at < transforms.Length; at++)
                {
                    ref Transform placed = ref transforms[at];
                    placed.TranslationY -= falls[at].Speed * context.DeltaTime;

                    Quaternion turned = Quaternion.Normalize(new Quaternion(placed.RotationX, placed.RotationY, placed.RotationZ, placed.RotationW)
                        * Quaternion.CreateFromAxisAngle(Vector3.UnitY, falls[at].Spin * context.DeltaTime));
                    (placed.RotationX, placed.RotationY, placed.RotationZ, placed.RotationW) = (turned.X, turned.Y, turned.Z, turned.W);

                    if (placed.TranslationY < Floor)
                    {
                        context.Commands.Despawn(entities[at]);
                    }
                }
            }
        }, structural: StructuralAccess.None.AndDespawn);
    }
}
