namespace Abyss.Core;

/// <summary>
/// Marks a static method as a system, so its access is derived from its signature instead of being
/// declared again by hand.
/// </summary>
/// <remarks>
/// <para>
/// Declared by hand, access is written twice (the query terms and the body using the spans) and
/// nothing checks they agree: declaring <c>position.Read()</c> and then writing the column is a
/// mistake the engine cannot catch, since it trusts the declaration.
/// </para>
/// <para>
/// The generator recognizes parameters by ref kind and type:
/// </para>
/// <list type="table">
/// <listheader><term>Parameter</term><description>Meaning</description></listheader>
/// <item><term><c>ref T</c></term><description>Write access to component <c>T</c>, one entity at a time</description></item>
/// <item><term><c>in T</c></term><description>Read access to component <c>T</c>, one entity at a time</description></item>
/// <item><term><c>Span&lt;T&gt;</c></term><description>Write access to component <c>T</c>, a whole chunk at a time</description></item>
/// <item><term><c>ReadOnlySpan&lt;T&gt;</c></term><description>Read access to component <c>T</c>, a whole chunk at a time</description></item>
/// <item><term><c>in SystemContext</c></term><description>Delta time, frame number, and the raw chunks</description></item>
/// </list>
/// <para>
/// Per-entity and per-chunk forms cannot be mixed in one signature: the first is a loop body and the
/// second is the loop. For each marked method the generator emits an <c>Add&lt;Name&gt;</c> helper on
/// the containing type, which registers the system with a <see cref="Schedule"/>; the containing type
/// and every type enclosing it must be <c>partial</c>.
/// </para>
/// <example>
/// <code>
/// public static partial class MovementSystems
/// {
///     [AbyssSystem]
///     private static void Integrate(ref Position position, in Velocity velocity, in SystemContext context)
///     {
///         position.X += velocity.X * context.DeltaTime;
///     }
/// }
///
/// // elsewhere:
/// MovementSystems.AddIntegrate(schedule, position, velocity);
/// </code>
/// </example>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class AbyssSystemAttribute : Attribute
{
    /// <summary>
    /// Display name for the system. Defaults to <c>ContainingType.MethodName</c>.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Whether the system's chunks run in slices across the machine's cores, through
    /// <see cref="SystemContext.ForEachChunkParallel"/>, instead of one after another on one thread.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For many independent entities that each read and write only their own row; with a few hundred,
    /// splitting the work costs more than it saves.
    /// </para>
    /// <para>
    /// A parallel system may read resources (<c>Res&lt;T&gt;</c>) but not write them, and cannot use
    /// <c>context.Commands</c>, <c>Gizmos</c>, <c>Assets</c>, <c>Scenes</c>, <c>Services</c>, <c>Events</c> or
    /// <c>ResourceMut</c>, since each slice would write them from another thread. The generator refuses
    /// them where it can see them, and the context where it cannot; do that work in a system that runs
    /// after.
    /// </para>
    /// <code>
    /// [AbyssSystem(Parallel = true)]
    /// [MethodImpl(MethodImplOptions.AggressiveInlining)]
    /// private static void Integrate(ref Position position, in Velocity velocity, in SystemContext context)
    /// {
    ///     position.X += velocity.X * context.DeltaTime;
    /// }
    /// </code>
    /// </remarks>
    public bool Parallel { get; set; }

    /// <summary>
    /// Whether the system runs at the game's fixed rate instead of once a frame: its generated <c>Add</c>
    /// puts it in the schedule's <see cref="Schedule.Fixed"/> systems, run once per step of the game's
    /// fixed clock with the step (a sixtieth of a second unless the project's Time settings say
    /// otherwise) as its <see cref="SystemContext.DeltaTime"/>.
    /// </summary>
    /// <remarks>
    /// For what must behave the same at any frame rate: forces, velocities, and anything a physics step
    /// reads or writes.
    /// <code>
    /// [AbyssSystem(Fixed = true)]
    /// [MethodImpl(MethodImplOptions.AggressiveInlining)]
    /// private static void Fall(ref Velocity velocity, in SystemContext context)
    /// {
    ///     velocity.Y -= 9.81f * context.DeltaTime;
    /// }
    /// </code>
    /// </remarks>
    public bool Fixed { get; set; }

    /// <summary>
    /// Whether the system sets the players' controls for each fixed step: its generated <c>Add</c> puts it in the
    /// schedule's <see cref="Schedule.Input"/> systems, run at the start of each step, before the fixed systems, and the
    /// only place <see cref="GameNetwork.SetInput{T}"/> may be called.
    /// </summary>
    /// <remarks>
    /// It reads the devices as a fixed system does, what happened since the step before, and sets a component marked
    /// <see cref="NetInputAttribute"/>, which the fixed systems then read from the entities the player controls.
    /// <code>
    /// [AbyssSystem(Input = true)]
    /// private static void Steer(in SystemContext context)
    /// {
    ///     context.Network.SetInput(new Steer
    ///     {
    ///         Move = context.Input.Vector(Actions.Player.Move),
    ///         Jump = context.Input.Pressed(Actions.Player.Jump),
    ///     });
    /// }
    /// </code>
    /// </remarks>
    public bool Input { get; set; }

    /// <summary>
    /// Whether the fixed system moves entities whose <see cref="Networked.Movement"/> is <see cref="NetMovement.Predicted"/>:
    /// on a player's machine it moves the player's own copies at once, and runs again over the steps since each time the
    /// server's state of a step comes back different. Only with <see cref="Fixed"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// On a player's machine it sees only the copies that player predicts, each with the input of its step; on a server, every
    /// entity it matches, as any fixed system. So it moves an entity by its <see cref="NetInputAttribute"/> input and what is
    /// copied of it - its Transform and its <see cref="ReplicatedAttribute"/> components - and nothing else: what it reads
    /// of anything the server does not copy is not put right.
    /// </para>
    /// <para>
    /// As it runs again, <see cref="GameNetwork.IsReplaying"/> is true: a sound or an effect belongs in its first run alone.
    /// A networked instance a player's input makes, such as a thrown ball, is spawned with
    /// <see cref="GameNetwork.Spawn"/>, which builds it at once in that player's game and spawns it again in place as a step
    /// runs again.
    /// </para>
    /// <code>
    /// [AbyssSystem(Fixed = true, Predicted = true)]
    /// private static void Move(ref Transform transform, in Steer steer, in SystemContext context)
    /// {
    ///     transform.Translation += new Vector3(steer.Move.X, 0f, steer.Move.Y) * 5f * context.DeltaTime;
    /// }
    /// </code>
    /// </remarks>
    public bool Predicted { get; set; }
}
