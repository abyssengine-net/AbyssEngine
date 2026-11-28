namespace Abyss.Core;

/// <summary>
/// What an addressable file is loaded by: its address, which a game names it by wherever the file is,
/// and the labels it is found by among others.
/// </summary>
/// <remarks>
/// <para>
/// <b>Kept in the file's sidecar</b>, beside its identity, so moving or renaming the file keeps both;
/// see <see cref="AssetDatabase.SetAddress"/>. A file with none is not addressable, and is loaded by
/// its path.
/// </para>
/// <para>
/// <b>An address is matched exactly</b>, letter for letter and case for case, as a label is. It may
/// not hold <c>#</c>, which is what names a piece of a file after its address -
/// <c>pyramid#Mesh0/Primitive0</c> - as it does after a path.
/// </para>
/// <para>
/// <b>Its group is the pack it is built into</b>: <see cref="DefaultGroup"/>, the game's main pack,
/// unless it is put in another; see <see cref="AddressableSettings"/>.
/// </para>
/// </remarks>
public sealed class AssetAddress : IEquatable<AssetAddress>
{
    /// <summary>The group what says none is in: the game's main pack.</summary>
    public const string DefaultGroup = "Default";

    /// <summary>An address, its labels and its group; the labels trimmed, each once, in order.</summary>
    /// <param name="address">The address, which <see cref="Problem"/> finds nothing wrong with.</param>
    /// <param name="labels">The labels, if any.</param>
    /// <param name="group">The group, trimmed; <see cref="DefaultGroup"/> for null or nothing.</param>
    /// <exception cref="ArgumentException">The address is not one; see <see cref="Problem"/>.</exception>
    public AssetAddress(string address, IEnumerable<string>? labels = null, string? group = null)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (Problem(address) is string why)
        {
            throw new ArgumentException(why, nameof(address));
        }

        Address = address;
        Labels = [.. (labels ?? [])
            .Select(label => label.Trim())
            .Where(label => label.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
        Group = group?.Trim() is { Length: > 0 } named ? named : DefaultGroup;
    }

    /// <summary>What a game loads the file by.</summary>
    public string Address { get; }

    /// <summary>What it is found by with others, in order; none for none.</summary>
    public IReadOnlyList<string> Labels { get; }

    /// <summary>The group it is built into the pack of: <see cref="DefaultGroup"/>, or another.</summary>
    public string Group { get; }

    /// <summary>Whether it is in the main pack's group, <see cref="DefaultGroup"/>.</summary>
    public bool InDefault => Group == DefaultGroup;

    /// <summary>What is wrong with an address, or null for nothing.</summary>
    /// <param name="address">The address as it would be kept.</param>
    public static string? Problem(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.Trim().Length == 0)
        {
            return "an address cannot be empty";
        }

        if (address.Trim().Length != address.Length)
        {
            return "an address cannot start or end with a space";
        }

        return address.Contains('#', StringComparison.Ordinal)
            ? "an address cannot hold #, which names a piece of a file after it"
            : null;
    }

    /// <summary>The address a path is simplified to: the file's name, its folders and extension taken off.</summary>
    /// <param name="path">The file's path: <c>prefabs/enemy.prefab</c> is <c>enemy</c>.</param>
    public static string Simplified(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string name = System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.Source(path).Replace('\\', '/'));
        return name.Length == 0 || Problem(name) is not null ? path : name;
    }

    /// <summary>The same address and group with <paramref name="labels"/> in place of its own.</summary>
    public AssetAddress With(IEnumerable<string> labels) => new(Address, labels, Group);

    /// <summary>The same labels and group under <paramref name="address"/>.</summary>
    public AssetAddress At(string address) => new(address, Labels, Group);

    /// <summary>The same address and labels in <paramref name="group"/>.</summary>
    public AssetAddress In(string group) => new(Address, Labels, group);

    /// <inheritdoc/>
    public bool Equals(AssetAddress? other) =>
        other is not null && Address == other.Address && Group == other.Group && Labels.SequenceEqual(other.Labels, StringComparer.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as AssetAddress);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Address, StringComparer.Ordinal);
        hash.Add(Group, StringComparer.Ordinal);
        foreach (string label in Labels)
        {
            hash.Add(label, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>The address, its labels after it, and its group if it is not the default.</summary>
    public override string ToString() =>
        (Labels.Count == 0 ? Address : $"{Address} [{string.Join(", ", Labels)}]") + (InDefault ? string.Empty : $" in {Group}");
}
