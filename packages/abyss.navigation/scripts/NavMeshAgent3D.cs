using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>How well a <see cref="NavMeshAgent3D"/> steers around the others as it walks.</summary>
public enum NavMeshAvoidance3D
{
    /// <summary>Not at all: it walks through them.</summary>
    None,

    /// <summary>The least well, and the cheapest.</summary>
    Low,

    /// <summary>Better.</summary>
    Medium,

    /// <summary>Better still.</summary>
    Good,

    /// <summary>The best, and the dearest.</summary>
    High,
}

/// <summary>
/// Something that walks the navmesh of its agent type to where it is sent — <see cref="Destination"/>,
/// or <see cref="Target"/>'s entity wherever that goes — along a path around what is in its way,
/// steering around the other agents and the obstacles that move. While the game plays, never while it
/// is edited.
/// </summary>
/// <remarks>
/// <para>
/// <b>It moves its entity</b>: puts it where it walks on the navmesh, <see cref="BaseOffset"/> above
/// it, and turns its +Z, where an imported model faces, to where it walks. With
/// <see cref="UpdatePosition"/> or <see cref="UpdateRotation"/> off it only steers: a system or a
/// Rigidbody 3D moves the entity, reading <see cref="Velocity"/>, and the agent follows where it went.
/// </para>
/// <para>
/// <b>Sent by its fields</b>: a system sets <see cref="Destination"/> and <see cref="HasDestination"/>,
/// or <see cref="Target"/>, and the agent goes; <see cref="Stopped"/> halts it where it is.
/// </para>
/// <para>
/// <b>Across links</b> (<see cref="NavMeshLink3D"/>) on its path: it walks to the link's start, then
/// jumps in an arc to its end where the two differ in height by more than its step or a gap lies
/// between, and walks straight across otherwise, at its <see cref="Speed"/>; <see cref="OnLink"/> is set
/// meanwhile and <see cref="LinkProgress"/> goes from 0 to 1. With <see cref="AutoTraverse"/> off it
/// stops as it comes to the link, a step or two from its start, and waits for the game's code, which
/// moves its entity across (<see cref="LinkStart"/> to <see cref="LinkEnd"/>) and clears
/// <see cref="OnLink"/>; it walks on from where its entity is then.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/navigation/agents#nav-mesh-agent-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshAgent3D
{
    /// <summary>Which agent type it is: its place in Project Settings ▸ Navigation, which says how wide and tall it is.</summary>
    [Tooltip("Which agent type it is: its size, and the navmesh it walks. Project Settings ▸ Navigation lists them.")]
    public int AgentType;

    /// <summary>How fast it walks, in meters a second.</summary>
    [Tooltip("How fast it walks, in meters a second.")]
    public float Speed = 3.5f;

    /// <summary>How fast it turns to where it walks, in degrees a second.</summary>
    [Tooltip("How fast it turns to where it walks, in degrees a second.")]
    public float AngularSpeed = 120f;

    /// <summary>How fast it gets up to speed, and slows, in meters a second each second.</summary>
    [Tooltip("How fast it gets up to speed, and slows down, in meters a second each second.")]
    public float Acceleration = 8f;

    /// <summary>How near where it is sent it stops, in meters.</summary>
    [Tooltip("How near where it is sent it stops, in meters.")]
    public float StoppingDistance;

    /// <summary>Whether it slows as it comes to where it is sent, rather than walking into it at speed.</summary>
    [Tooltip("Whether it slows as it comes to where it is sent, rather than arriving at full speed.")]
    public bool AutoBraking = true;

    /// <summary>How far above the navmesh its entity is put, in meters: where the entity's middle is above its feet.</summary>
    [Tooltip("How far above the navmesh its entity is put, in meters: from its feet to the entity's middle.")]
    public float BaseOffset;

    /// <summary>How well it steers around the others.</summary>
    [Tooltip("How well it steers around other agents and moving obstacles: better costs more.")]
    public NavMeshAvoidance3D Avoidance = NavMeshAvoidance3D.High;

    /// <summary>How readily it gives way, 0 to 99: one numbered higher steps aside for one numbered lower.</summary>
    [Tooltip("How readily it gives way, 0 to 99: an agent numbered higher steps aside more for one numbered lower.")]
    [Range(0, 99)]
    public int Priority = 50;

    /// <summary>Whether it puts its entity where it walks; off, something else moves the entity and it follows.</summary>
    [Tooltip("Whether it moves its entity. Off, it only steers: a system or a physics body moves the entity, by its Velocity.")]
    public bool UpdatePosition = true;

    /// <summary>Whether it turns its entity to where it walks.</summary>
    [Tooltip("Whether it turns its entity to face where it walks.")]
    public bool UpdateRotation = true;

    /// <summary>Where it is sent, where <see cref="HasDestination"/> says it is sent anywhere and <see cref="Target"/> names nothing.</summary>
    [Tooltip("Where it walks to, while Has Destination is on and Target is None.")]
    public Vector3 Destination;

    /// <summary>Whether it is sent to <see cref="Destination"/>.</summary>
    [Tooltip("Whether it walks to Destination.")]
    public bool HasDestination;

    /// <summary>An entity it follows wherever that goes, before <see cref="Destination"/>.</summary>
    [Tooltip("An entity it follows wherever that goes. While one is named, Destination is not walked to.")]
    public EntityRef Target;

    /// <summary>Whether it stands where it is, though it is sent somewhere.</summary>
    [Tooltip("Whether it stands where it is, though it is sent somewhere.")]
    public bool Stopped;

    /// <summary>The areas it walks, a bit each, as Project Settings ▸ Navigation lists them: Walkable's the lowest; -1 for every one.</summary>
    [Tooltip("The areas it walks: its path goes only across these, floors and links.")]
    public int AreaMask = -1;

    /// <summary>Whether it crosses a link by itself; off, it waits as it comes to one for the game's code to move it across.</summary>
    [Tooltip("Whether it crosses a link by itself: a jump where the ends differ in height or a gap lies between, a walk otherwise. Off, it stops as it comes to a link and waits for the game's code to move it across and clear On Link.")]
    public bool AutoTraverse = true;

    /// <summary>How it moves, in meters a second each way: what a system moving its entity itself walks it at.</summary>
    [HideInInspector]
    public Vector3 Velocity;

    /// <summary>How far it has left to walk along its path, in meters; 0 with nowhere to go.</summary>
    [HideInInspector]
    public float RemainingDistance;

    /// <summary>Whether it has come to where it was sent, within <see cref="StoppingDistance"/>.</summary>
    [HideInInspector]
    public bool Arrived;

    /// <summary>Whether it stands on the navmesh of its agent type; false where it was put where none is.</summary>
    [HideInInspector]
    public bool OnNavMesh;

    /// <summary>
    /// Whether it is crossing a link, from the moment it comes to the link until it is on the far side.
    /// With <see cref="AutoTraverse"/> off, the game's code clears it once the agent is across, and the
    /// agent walks on from where its entity is.
    /// </summary>
    [HideInInspector]
    public bool OnLink;

    /// <summary>How far across the link it is, 0 at its start to 1 at its end: what an animator plays a jump by.</summary>
    [HideInInspector]
    public float LinkProgress;

    /// <summary>The end of the link it crosses from, on the navmesh, in the world.</summary>
    [HideInInspector]
    public Vector3 LinkStart;

    /// <summary>The end of the link it crosses to, on the navmesh, in the world.</summary>
    [HideInInspector]
    public Vector3 LinkEnd;

    /// <summary>Of the first agent type, walking as most engines' first agent does.</summary>
    public NavMeshAgent3D()
    {
    }
}
