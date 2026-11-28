namespace Abyss.Core.Scenes;

/// <summary>How a scene is written: what a project says of every scene it saves.</summary>
/// <remarks>
/// Reading takes nothing of the kind. A field a file leaves out comes back as a load starts it,
/// whichever way the file was written, so a scene written one way opens in a project set the other.
/// </remarks>
public sealed record SceneWriting
{
    /// <summary>What a project that says nothing writes: only what a load would not give back.</summary>
    public static SceneWriting Default { get; } = new();

    /// <summary>
    /// Whether every field of every component is written, even one a load would give the same
    /// value - what <see cref="SerializeAllFieldsAttribute"/> says of one component, said of all of
    /// them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Off, a scene writes what somebody chose</b>: a field holding what a load would give it is
    /// not stored. A file is short and a change to it is the change somebody made; but a default
    /// changed in a later build - the game's, or Bevy's in an upgrade - changes every scene that left
    /// that field out.
    /// </para>
    /// <para>
    /// <b>On, a scene writes every field it can hold</b>, and every component another would bring
    /// back: a value written down keeps its meaning whatever a later build starts it as. Longer
    /// files, and a team that would rather review them than find a scene changed under it.
    /// </para>
    /// <para>
    /// The editor takes it from the game's project file, where the whole team shares it:
    /// <c>&lt;AbyssForceSerializeAllFields&gt;true&lt;/AbyssForceSerializeAllFields&gt;</c>. Either
    /// way what a file cannot hold is left out, and a prefab's instance writes only what differs
    /// from the prefab.
    /// </para>
    /// </remarks>
    public bool ForceSerializeAllFields { get; init; }
}
