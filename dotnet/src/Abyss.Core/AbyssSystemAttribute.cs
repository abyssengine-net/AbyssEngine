namespace Abyss.Core;

/// <summary>
/// Marks a static method as a system, so its access is derived from its signature instead of
/// declared a second time by hand.
/// </summary>
/// <remarks>
/// <para>
/// Declared by hand, access is written twice (the query terms, and the body using the spans) and
/// nothing checks they agree: declaring <c>position.Read()</c> and writing the column is the one
/// mistake the engine cannot catch, as it trusts the declaration.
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
/// The per-entity and per-chunk forms cannot be mixed in one signature: the first is a loop body
/// and the second is the loop itself.
/// </para>
/// <para>
/// For each marked method the generator emits an <c>Add&lt;Name&gt;</c> helper on the containing type,
/// which registers the system with a <see cref="Schedule"/>. The containing type, and every type
/// enclosing it, must be <c>partial</c>.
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
    /// Whether the system's chunks are run a slice at a time across the machine's cores, through
    /// <see cref="SystemContext.ForEachChunkParallel"/>, rather than one after another on one
    /// thread.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For many entities that each stand alone, reading and writing only their own row. With a few
    /// hundred, handing out slices costs more than it saves.
    /// </para>
    /// <para>
    /// A parallel system may read resources (<c>Res&lt;T&gt;</c>) but not write them, and cannot use
    /// <c>context.Commands</c>, <c>Gizmos</c>, <c>Assets</c>, <c>Scenes</c>, <c>Services</c>, <c>Events</c> or
    /// <c>ResourceMut</c>, as each slice would write them from another thread. The generator refuses them
    /// where it can see them, and the context where it cannot; do that in a system that runs after.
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
    /// Whether the system runs at the game's fixed rate rather than once a frame: its generated
    /// <c>Add</c> puts it in the schedule's <see cref="Schedule.Fixed"/> systems, run once for each
    /// step of the game's fixed clock, with the step — a sixtieth of a second unless the project's
    /// Time settings say otherwise — as its <see cref="SystemContext.DeltaTime"/>.
    /// </summary>
    /// <remarks>
    /// For what must move the same however fast the game draws: forces, velocities, and anything a
    /// physics step reads or writes.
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
}
