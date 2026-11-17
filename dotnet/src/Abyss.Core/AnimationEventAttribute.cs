namespace Abyss.Core;

/// <summary>
/// Marks a plain-data struct as an event a clip can fire: placed on a clip's timeline in its model's
/// inspector, its fields filled in there, and read by a game's systems as the clip passes it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Described as a component is</b>, by the same generator: its fields measured rather than
/// written down, flattened with dotted names, and shown as <c>[Range]</c>, <c>[Tooltip]</c> and
/// <c>[HideInInspector]</c> say. It is registered with the world as a component nothing carries, so
/// an inspector edits its fields with the widgets a component's get; Add Component never lists it.
/// </para>
/// <para>
/// <b>Kept by its name.</b> A clip's events are written into its model's import settings by the
/// type's name, and its fields by theirs, as a scene keeps a component, so renaming the struct
/// leaves the events on clips naming the old one. The struct must be <c>partial</c>.
/// </para>
/// <example>
/// <code>
/// [AnimationEvent]
/// [StructLayout(LayoutKind.Sequential)]
/// public partial struct Footstep
/// {
///     public Foot Foot;
///     [Range(0f, 1f)] public float Volume;
/// }
///
/// foreach (Fired&lt;Footstep&gt; step in context.Events&lt;Footstep&gt;())
/// {
///     Sounds.Play(step.Animator, step.Event.Foot, step.Event.Volume);
/// }
/// </code>
/// </example>
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class AnimationEventAttribute : Attribute
{
    /// <summary>The name a clip's events name it by; defaults to the type name.</summary>
    public string? Name { get; set; }
}
