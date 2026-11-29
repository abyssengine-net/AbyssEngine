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
    /// Whether every field of every component is written, even one a load would give the same value:
    /// what <see cref="SerializeAllFieldsAttribute"/> does for one component, done for all.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Off, a scene records only what was chosen: a field holding its load-time default is not stored.
    /// Files are short and a diff shows only the change someone made, but a default changed in a later
    /// build (the game's, or Bevy's in an upgrade) changes every scene that omitted the field.
    /// </para>
    /// <para>
    /// On, a scene writes every field it can hold, and every component another would add back, so a
    /// written value keeps its meaning whatever a later build defaults to: longer files, for a team that
    /// would rather review them than find a scene changed underneath it.
    /// </para>
    /// <para>
    /// The editor reads it from the game's project file, shared by the whole team:
    /// <c>&lt;AbyssForceSerializeAllFields&gt;true&lt;/AbyssForceSerializeAllFields&gt;</c>. Either way, what a
    /// file cannot hold is omitted, and a prefab instance writes only its differences from the prefab.
    /// </para>
    /// </remarks>
    public bool ForceSerializeAllFields { get; init; }
}
