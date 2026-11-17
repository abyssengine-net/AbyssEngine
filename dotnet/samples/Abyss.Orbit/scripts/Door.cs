using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>A door that opens, waits, and closes again, over and over.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Swing
{
    /// <summary>How long it stays open, or shut, in seconds.</summary>
    [Range(1f, 20f)]
    [Tooltip("How long it stays open, or shut, in seconds.")]
    public float Every;

    /// <summary>Whether it is open: 1, or shut: 0.</summary>
    [HideInInspector]
    public int Open;

    /// <summary>How long it has been open, or shut, in seconds.</summary>
    [HideInInspector]
    public float Since;

    /// <summary>How many times it has slammed shut since the game began.</summary>
    [Tooltip("How many times it has slammed shut since Play: counted from its Close's event.")]
    public int Slams;
}

/// <summary>The door hitting its frame: an event at the end of its Close.</summary>
[AnimationEvent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Slam
{
    /// <summary>How hard.</summary>
    [Range(0f, 1f)]
    public float Strength;
}

/// <summary>The door's two clips, once they are asked for, as <see cref="ClipId.Value"/>s.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DoorClips
{
    /// <summary>Open: a quarter turn of its hinge, eased.</summary>
    public ulong Open;

    /// <summary>Close: back again.</summary>
    public ulong Close;
}

/// <summary>
/// What swings a door while the game plays: its Open clip, then a while later its Close, each played
/// once and cut to at once, since each starts where the other ends.
/// </summary>
/// <remarks>
/// The door is <c>models/door.gltf</c>, which <c>tools/make-door.ps1</c> writes: a frame, and a panel
/// on a hinge its two clips turn. Played only as it changes, where a fox's clips are asked for at
/// every frame: a clip played once stays at its end, which is the door open or shut.
/// </remarks>
public static class Doors
{
    /// <summary>The model the door is an instance of.</summary>
    public static PrefabAddress Model => Addresses.Models.Door;

    /// <summary>Adds it to a schedule.</summary>
    public static void Add(Schedule schedule, ComponentType<Swing> swing)
    {
        World world = schedule.World;
        ResourceType<DoorClips> clips = world.RegisterResource<DoorClips>();
        world.InsertResource(clips);

        schedule.Add("Doors", [swing.Write()], default, [clips.Write()], context =>
        {
            ref DoorClips loaded = ref context.ResourceMut<DoorClips>(0).Value;
            if (loaded.Open == 0)
            {
                loaded.Open = context.Assets.LoadClip(Addresses.Models.Door.Open).Value;
                loaded.Close = context.Assets.LoadClip(Addresses.Models.Door.Close).Value;
            }

            // The slams the clips fired on the last frame, each on the door it is.
            IReadOnlyList<Fired<Slam>> slams = context.Events<Slam>();

            foreach (Chunk chunk in context.Chunks)
            {
                Span<Swing> doors = chunk.GetSpan<Swing>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;

                for (int at = 0; at < doors.Length; at++)
                {
                    ref Swing door = ref doors[at];
                    foreach (Fired<Slam> slam in slams)
                    {
                        if (slam.Animator == entities[at])
                        {
                            door.Slams++;
                        }
                    }

                    door.Since += context.DeltaTime;
                    if (door.Since < door.Every)
                    {
                        continue;
                    }

                    door.Since = 0f;
                    door.Open = 1 - door.Open;
                    context.Commands.Play(entities[at], new ClipId(door.Open == 1 ? loaded.Open : loaded.Close), loop: false);
                }
            }
        }, structural: StructuralAccess.None.AndAnimate);
    }
}
