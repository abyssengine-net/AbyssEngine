using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>How well a <see cref="NavMeshAgent2D"/> steers around other agents and moving obstacles: better costs more.</summary>
public enum NavMeshAvoidance2D
{
    /// <summary>Not at all: it walks through them.</summary>
    None,

    /// <summary>A little.</summary>
    Low,

    /// <summary>Middling.</summary>
    Medium,

    /// <summary>Well.</summary>
    Good,

    /// <summary>Best, at the most cost.</summary>
    High,
}

/// <summary>
/// Something that walks a navmesh in 2D while the game plays: sent to <see cref="Destination"/>, or after
/// <see cref="Target"/>, it walks there around walls, obstacles and other agents at its
/// <see cref="Speed"/>, moving its entity along X and Y. What it does is in its fields as it goes:
/// <see cref="Velocity"/>, <see cref="RemainingDistance"/>, <see cref="Arrived"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Of an agent type</b>, as Project Settings ▸ Navigation lists them: its radius is the agent's,
/// and it walks the navmesh of a <see cref="NavMeshSurface2D"/> baked for that type.
/// </para>
/// <para>
/// <b>Only while the game plays</b>: edited, it stands where it is put.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/navigation/agents#nav-mesh-agent-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshAgent2D
{
    /// <summary>Which agent type it is: its place in Project Settings ▸ Navigation.</summary>
    [Tooltip("Which agent type it is: its size, and the navmesh it walks. Project Settings ▸ Navigation lists them.")]
    public int AgentType;

    /// <summary>How fast it walks, in units a second.</summary>
    [Tooltip("How fast it walks, in units a second.")]
    public float Speed = 3.5f;

    /// <summary>How fast it turns to where it walks, in degrees a second, where it turns.</summary>
    [Tooltip("How fast it turns to where it walks, in degrees a second, while Update Rotation is on.")]
    public float AngularSpeed = 360f;

    /// <summary>How fast it gets up to speed, and slows down, in units a second each second.</summary>
    [Tooltip("How fast it gets up to speed, and slows down, in units a second each second.")]
    public float Acceleration = 8f;

    /// <summary>How near where it is sent it stops.</summary>
    [Tooltip("How near where it is sent it stops, in units.")]
    public float StoppingDistance;

    /// <summary>Whether it slows as it comes to where it is sent.</summary>
    [Tooltip("Whether it slows as it comes to where it is sent, rather than arriving at full speed.")]
    public bool AutoBraking = true;

    /// <summary>How well it steers around other agents and moving obstacles.</summary>
    [Tooltip("How well it steers around other agents and moving obstacles: better costs more.")]
    public NavMeshAvoidance2D Avoidance = NavMeshAvoidance2D.High;

    /// <summary>How readily it gives way, 0 to 99: one numbered higher steps aside more for one numbered lower.</summary>
    [Tooltip("How readily it gives way, 0 to 99: an agent numbered higher steps aside more for one numbered lower.")]
    [Range(0, 99)]
    public int Priority = 50;

    /// <summary>Whether it moves its entity; off, it only steers, and something else moves the entity by its velocity.</summary>
    [Tooltip("Whether it moves its entity. Off, it only steers: a system or a physics body moves the entity, by its Velocity.")]
    public bool UpdatePosition = true;

    /// <summary>Whether it turns its entity about Z so the entity's up points the way it walks.</summary>
    [Tooltip("Whether it turns its entity so the entity's up, its Y, points the way it walks.")]
    public bool UpdateRotation;

    /// <summary>Where it walks to, in world space, while <see cref="HasDestination"/> is on and <see cref="Target"/> names nothing.</summary>
    [Tooltip("Where it walks to, while Has Destination is on and Target is None.")]
    public Vector2 Destination;

    /// <summary>Whether it walks to <see cref="Destination"/>.</summary>
    [Tooltip("Whether it walks to Destination.")]
    public bool HasDestination;

    /// <summary>An entity it follows wherever that goes; while one is named, <see cref="Destination"/> is not walked to.</summary>
    [Tooltip("An entity it follows wherever that goes. While one is named, Destination is not walked to.")]
    public EntityRef Target;

    /// <summary>Whether it stands where it is, though it is sent somewhere.</summary>
    [Tooltip("Whether it stands where it is, though it is sent somewhere.")]
    public bool Stopped;

    /// <summary>The areas it walks, a bit each by their place in Project Settings ▸ Navigation: every one to begin with.</summary>
    [Tooltip("The areas it walks: its path goes only across these.")]
    public int AreaMask = -1;

    /// <summary>Whether it crosses a link by itself; off, it stops as it comes to one and waits for the game's code.</summary>
    [Tooltip("Whether it crosses a link by itself. Off, it stops as it comes to a link and waits for the game's code to move it across and clear On Link.")]
    public bool AutoTraverse = true;

    /// <summary>How fast and which way it walks now, in units a second.</summary>
    [HideInInspector]
    public Vector2 Velocity;

    /// <summary>How far it has left to walk to where it is sent.</summary>
    [HideInInspector]
    public float RemainingDistance;

    /// <summary>Whether it came to where it was sent, and stopped there.</summary>
    [HideInInspector]
    public bool Arrived;

    /// <summary>Whether it stands on a navmesh of its type.</summary>
    [HideInInspector]
    public bool OnNavMesh;

    /// <summary>Whether it is on a link: set as it starts across, and cleared as it lands, or by the game's code that moved it across.</summary>
    [HideInInspector]
    public bool OnLink;

    /// <summary>How far across its link it is, 0 to 1.</summary>
    [HideInInspector]
    public float LinkProgress;

    /// <summary>Where the link it crosses starts, in world space.</summary>
    [HideInInspector]
    public Vector2 LinkStart;

    /// <summary>Where the link it crosses ends, in world space.</summary>
    [HideInInspector]
    public Vector2 LinkEnd;

    /// <summary>Of the first agent type, sent nowhere, moving its entity and leaving it turned as it is.</summary>
    public NavMeshAgent2D()
    {
    }
}
