namespace Abyss.Core;

/// <summary>
/// Marks a plain-data struct as a component the engine should be able to describe.
/// </summary>
/// <remarks>
/// <para>
/// A component registered without a field table is only a size and an alignment: stored and written
/// whole, but with no names to show or offsets to edit. This gives a game's component its table.
/// </para>
/// <para>
/// <b>The generator does not write offsets down:</b> it emits code measuring each from a real value,
/// so the table is what the CLR chose for this build, as the Rust side takes every offset from
/// <c>offset_of!</c> or reflection. A typed layout goes quietly wrong once the struct changes.
/// </para>
/// <para>
/// The struct must be <c>partial</c>, as the generator adds members. Fields the engine cannot describe
/// are skipped with a warning, not a build error.
/// </para>
/// <example>
/// <code>
/// [AbyssComponent]
/// [StructLayout(LayoutKind.Sequential)]
/// public partial struct Spin
/// {
///     public float Speed;
///     public float Phase;
/// }
///
/// ComponentType&lt;Spin&gt; spin = Spin.Register(world);
/// </code>
/// </example>
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class AbyssComponentAttribute : Attribute
{
    /// <summary>The name the engine knows the component by; defaults to the type name.</summary>
    /// <remarks>
    /// It is what an inspector shows and what a saved scene would name, so it is worth setting
    /// when the CLR type name is an implementation detail.
    /// </remarks>
    public string? Name { get; set; }

    /// <summary>
    /// The page that documents the component, which the <b>?</b> on its header in the editor's
    /// Inspector opens, as F1 does with the pointer over it: a whole address,
    /// <c>https://example.com/docs/spin</c>, or a page of the Abyss Manual by its path there,
    /// <c>manual/concepts/ecs</c>, opened at the editor's own version.
    /// </summary>
    /// <remarks>
    /// Without one, a component of the engine's or of an official package has its page in the
    /// Scripting API, and any other has no <b>?</b>.
    /// </remarks>
    public string? Page { get; set; }
}
