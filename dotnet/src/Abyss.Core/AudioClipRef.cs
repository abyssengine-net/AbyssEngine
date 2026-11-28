using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A sound clip a component names, kept by its identity, which the inspector's slot is given by
/// dragging a sound file onto it from the Project panel.
/// </summary>
/// <remarks>
/// <para>
/// <b>An identity, not a path</b>, so moving or renaming the file never breaks it: a scene writes
/// the path beside it, which is what it falls back on when the identity is not found. Nothing is
/// loaded by holding one; <see cref="AssetAccess.LoadAudioClip(AudioClipRef)"/> loads it, and a
/// build packs every clip a scene's references name, addressable or not.
/// </para>
/// <para>
/// <b>Sixteen bytes, described as one field of two whole numbers</b>, as a <see cref="PrefabRef"/>
/// is, and as the engine's Audio Source holds its clip.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct AudioClipRef : IEquatable<AudioClipRef>
{
    // Laid out as its two halves; see AssetGuid.Low.
    private readonly AssetGuid _id;

    /// <summary>A reference to the sound clip of <paramref name="id"/>.</summary>
    public AudioClipRef(AssetGuid id) => _id = id;

    /// <summary>No clip.</summary>
    public static AudioClipRef None => default;

    /// <summary>Whether this names no clip.</summary>
    public bool IsNone => !_id.Known;

    /// <summary>The clip's identity; <see cref="AssetGuid.None"/> for none.</summary>
    public AssetGuid Id => _id;

    /// <summary>Two references to one clip.</summary>
    public static bool operator ==(AudioClipRef left, AudioClipRef right) => left.Equals(right);

    /// <summary>Two references to different clips.</summary>
    public static bool operator !=(AudioClipRef left, AudioClipRef right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(AudioClipRef other) => _id == other._id;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is AudioClipRef other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _id.GetHashCode();

    /// <summary>The identity, or <c>none</c>.</summary>
    public override string ToString() => IsNone ? "none" : Id.ToString();
}
