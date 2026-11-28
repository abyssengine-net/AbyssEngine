namespace Abyss.Core;

/// <summary>
/// Says what a field was called before, so what was kept under that name is found again: a field
/// is renamed without losing its saved value.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where it is read</b>: when a game's scripts are built again with the editor open, a value is
/// moved from the old field to the renamed one rather than dropped; and when a scene or a prefab
/// written before the rename is opened, the value the file keeps under the old name goes into the
/// field that has it now. A scene saved afterwards writes the new name, so the attribute can go
/// once every file that names the old one has been saved again.
/// </para>
/// <para>
/// <b>A name that is still there comes first.</b> A field the component still has by its own name
/// keeps its own value; only a name the component no longer has is looked for among what its
/// fields were called before. So a field given back the old name later is its own field, and a
/// file saved after the rename is read the same however often it is opened.
/// </para>
/// <para>
/// More than one, for a field renamed more than once. On a field holding a struct, it renames
/// everything inside it: <c>Velocity.X</c> is found as <c>Linear.X</c>. The name is the field's
/// own, not a path: on a field inside a struct it is that field's old name there.
/// </para>
/// <para>
/// <b>On a component's struct, it is what the component was called.</b> A scene names a component
/// by what it is called, so the old name has to be said. It is read in the same two places: a
/// rebuild moves the values of the component by the old name onto this one, and a scene or a
/// prefab naming the old one reads it into this one - only once nothing is called that now, and
/// only where no other component says it had the name too. The name is the component's as a scene
/// held it: its type's name, or the <see cref="AbyssComponentAttribute.Name"/> it had.
/// </para>
/// <example>
/// <code>
/// [AbyssComponent]
/// [FormerlySerializedAs("Hitpoints")]
/// public partial struct Health
/// {
///     [FormerlySerializedAs("Hp")]
///     public int Current;
/// }
/// </code>
/// </example>
/// </remarks>
/// <param name="oldName">The name of the field, or of the component, before the rename.</param>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
public sealed class FormerlySerializedAsAttribute(string oldName) : Attribute
{
    /// <summary>The name of the field, or of the component, before the rename.</summary>
    public string OldName { get; } = oldName;
}
