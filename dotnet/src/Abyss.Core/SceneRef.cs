using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A scene a component names — the level a door leads to — kept by its identity, which the
/// inspector's slot is given by dragging a <c>.scene</c> onto it from the Project panel.
/// </summary>
/// <remarks>
/// <para>
/// <b>An identity, not a path</b>, so moving or renaming the file never breaks it: a scene writes
/// the path beside it, which is what it falls back on when the identity is not found. Nothing is
/// loaded by holding one; <see cref="SceneAccess.Load(SceneRef, SceneMode, bool, ScenePace)"/>
/// loads it.
/// </para>
/// <para>
/// <b>A build packs the scene it names</b>, as every reference's file: one in no group goes into
/// the pack of the scene that names it, the main pack for one in Build Settings, and one an
/// addressable group holds stays in that group's pack.
/// </para>
/// <para>
/// <b>Sixteen bytes, described as one field of two whole numbers</b>, as a <see cref="PrefabRef"/> is.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct SceneRef : IEquatable<SceneRef>
{
    // Laid out as its two halves; see AssetGuid.Low.
    private readonly AssetGuid _id;

    /// <summary>A reference to the scene of <paramref name="id"/>.</summary>
    public SceneRef(AssetGuid id) => _id = id;

    /// <summary>No scene.</summary>
    public static SceneRef None => default;

    /// <summary>Whether this names no scene.</summary>
    public bool IsNone => !_id.Known;

    /// <summary>The scene's identity; <see cref="AssetGuid.None"/> for none.</summary>
    public AssetGuid Id => _id;

    /// <summary>Two references to one scene.</summary>
    public static bool operator ==(SceneRef left, SceneRef right) => left.Equals(right);

    /// <summary>Two references to different scenes.</summary>
    public static bool operator !=(SceneRef left, SceneRef right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(SceneRef other) => _id == other._id;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SceneRef other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _id.GetHashCode();

    /// <summary>The identity, or <c>none</c>.</summary>
    public override string ToString() => IsNone ? "none" : Id.ToString();
}
