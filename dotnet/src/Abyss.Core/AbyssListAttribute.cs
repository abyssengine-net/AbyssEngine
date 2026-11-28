namespace Abyss.Core;

/// <summary>
/// Marks a plain-data struct as the item of a list component: an entity carrying it holds a list
/// of them, as many as it needs, which grows and shrinks.
/// </summary>
/// <remarks>
/// <para>
/// <b>The list is the component.</b> A component is plain data the engine copies as bytes - a spawn,
/// a command buffer, a scene and Play's snapshot all do - so a list cannot be one of its fields: it
/// would be shared by every copy. The engine keeps each entity's items itself instead, frees them as
/// the component goes, and copies them where an entity is copied. Code reaches them through a
/// <see cref="DynamicList{T}"/>, a view it cannot keep: in a system from its chunk
/// (<see cref="Chunk.GetLists{T}"/>), and elsewhere through <see cref="World.ListOf{T}"/>.
/// </para>
/// <para>
/// The item is described as a component is, its fields shown in the Inspector as a list's
/// elements and saved by a scene. For a short list of a size known in advance, a
/// <see cref="FixedList8{T}"/> field in a component is plain data, and needs none of this.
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
