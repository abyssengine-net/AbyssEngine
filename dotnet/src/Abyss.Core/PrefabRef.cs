using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A prefab a component names: a hand-made <c>.prefab</c> or a model, kept by its identity, which
/// the inspector's slot is given by dragging the file onto it from the Project panel.
/// </summary>
/// <remarks>
/// <para>
/// <b>An identity, not a path</b>, so moving or renaming the file never breaks it: a scene writes
/// the path beside it, which is what it falls back on when the identity is not found. Nothing is
/// loaded by holding one; <see cref="AssetAccess.LoadPrefab(PrefabRef)"/> loads it, as a path or
/// an address is loaded, and a built game finds it through its pack's <see cref="AssetCatalog"/>.
/// </para>
/// <para>
/// <b>Sixteen bytes, described as one field of two whole numbers</b>: the identity's first eight
/// bytes and its last, as <see cref="Scenes.PrefabInstance"/> holds one. A component holding one is
/// copied, written and read back as any is.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct PrefabRef : IEquatable<PrefabRef>
{
    // Laid out as its two halves; see AssetGuid.Low.
    private readonly AssetGuid _id;

    /// <summary>A reference to the prefab or model of <paramref name="id"/>.</summary>
    public PrefabRef(AssetGuid id) => _id = id;

    /// <summary>A reference made of the two numbers it is held as.</summary>
    /// <param name="low">The identity's first eight bytes, little-endian.</param>
    /// <param name="high">Its last eight.</param>
    public PrefabRef(ulong low, ulong high) => _id = AssetGuid.FromHalves(low, high);

    /// <summary>No prefab.</summary>
    public static PrefabRef None => default;

    /// <summary>Whether this names no prefab.</summary>
    public bool IsNone => !_id.Known;

    /// <summary>The prefab's or the model's identity; <see cref="AssetGuid.None"/> for none.</summary>
    public AssetGuid Id => _id;

    /// <summary>The identity's first eight bytes, as the field's first number holds them.</summary>
    public ulong Low => _id.Low;

    /// <summary>Its last eight, as the field's second number holds them.</summary>
    public ulong High => _id.High;

    /// <summary>Two references to one prefab.</summary>
    public static bool operator ==(PrefabRef left, PrefabRef right) => left.Equals(right);

    /// <summary>Two references to different prefabs.</summary>
    public static bool operator !=(PrefabRef left, PrefabRef right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(PrefabRef other) => _id == other._id;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is PrefabRef other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _id.GetHashCode();

    /// <summary>The identity, or <c>none</c>.</summary>
    public override string ToString() => IsNone ? "none" : Id.ToString();
}
