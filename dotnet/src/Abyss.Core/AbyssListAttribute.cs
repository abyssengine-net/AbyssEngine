namespace Abyss.Core;

/// <summary>
/// Marks a plain-data struct as the item type of a list component: an entity with it holds a list
/// of them that grows and shrinks as needed.
/// </summary>
/// <remarks>
/// <para>
/// The list is the component. A component is plain data the engine copies as bytes (spawns, command
/// buffers, scenes and Play's snapshot all do), so a list cannot be one of its fields: every copy
/// would share it. Instead the engine keeps each entity's items, frees them with the component and
/// copies them when the entity is copied. Code reaches them through a <see cref="DynamicList{T}"/>, a
/// view it must not keep: in a system from its chunk (<see cref="Chunk.GetLists{T}"/>), elsewhere
/// through <see cref="World.ListOf{T}"/>.
/// </para>
/// <para>
/// The item is described like a component: the Inspector shows its fields as list elements, and
/// scenes save them. For a short list of known size, a <see cref="FixedList8{T}"/> field in a
/// component is plain data and needs none of this.
/// </para>
/// <example>
/// <code>
/// [AbyssList]
/// public partial struct Waypoint
/// {
///     public Vector3 Position;
///     public float Wait;
/// }
///
/// ListType&lt;Waypoint&gt; path = Waypoint.Register(world);
/// world.ListOf&lt;Waypoint&gt;(entity).Add(new Waypoint { Position = target });
/// </code>
/// </example>
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class AbyssListAttribute : Attribute
{
    /// <summary>The name the engine knows the list by; defaults to the type's.</summary>
    public string? Name { get; set; }

    /// <summary>
    /// The page that documents the list, which the <b>?</b> on its header in the editor's Inspector
    /// opens: a whole address, or a page of the Abyss Manual by its path there. See
    /// <see cref="AbyssComponentAttribute.Page"/>.
    /// </summary>
    public string? Page { get; set; }
}
