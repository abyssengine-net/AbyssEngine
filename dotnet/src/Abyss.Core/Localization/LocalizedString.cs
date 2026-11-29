using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A game string a component refers to: a string table entry, given in the player's language by
/// <see cref="Localization.Text(LocalizedString)"/>. Its Inspector slot picks it as Localize does for a
/// UI text, and code assigns a key: <c>Label = Strings.Menu.Play</c>.
/// </summary>
/// <remarks>
/// It stores the table's and entry's identities, never their names, so renaming either breaks
/// nothing; a scene writes the entry's name beside them for readers. It is twenty-four bytes,
/// described as one field of three integers (the table identity's first and last eight bytes, as
/// <see cref="PrefabRef"/> stores a prefab's, then the entry's), so a component holding one is copied,
/// written and read like any other.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct LocalizedString : IEquatable<LocalizedString>
{
    // The table laid out as its two halves (see AssetGuid.Low), then the entry.
    private readonly AssetGuid _table;
    private readonly ulong _entry;

    /// <summary>The entry <paramref name="entry"/> of the table of identity <paramref name="table"/>.</summary>
    public LocalizedString(AssetGuid table, uint entry)
    {
        _table = table;
        _entry = entry;
    }

    /// <summary>A string made of the three numbers it is held as.</summary>
    /// <param name="low">The table's identity's first eight bytes, little-endian.</param>
    /// <param name="high">Its last eight.</param>
    /// <param name="entry">The entry's identity.</param>
    public LocalizedString(ulong low, ulong high, ulong entry)
    {
        _table = AssetGuid.FromHalves(low, high);
        _entry = entry;
    }

    /// <summary>No string.</summary>
    public static LocalizedString None => default;

    /// <summary>Whether this names no string.</summary>
    public bool IsNone => !_table.Known;

    /// <summary>The table's identity; <see cref="AssetGuid.None"/> for none.</summary>
    public AssetGuid Table => _table;

    /// <summary>The entry's identity in its table.</summary>
    public uint Entry => (uint)_entry;

    /// <summary>The table's identity's first eight bytes, as the field's first number holds them.</summary>
    public ulong Low => _table.Low;

    /// <summary>Its last eight, as the field's second number holds them.</summary>
    public ulong High => _table.High;

    /// <summary>The string a key names, its name left behind: <c>Label = Strings.Menu.Play</c>.</summary>
    public static implicit operator LocalizedString(StringKey key) => new(key.Table, key.Entry);

    /// <summary>Two references to one string.</summary>
    public static bool operator ==(LocalizedString left, LocalizedString right) => left.Equals(right);

    /// <summary>Two references to different strings.</summary>
    public static bool operator !=(LocalizedString left, LocalizedString right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(LocalizedString other) => _table == other._table && _entry == other._entry;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is LocalizedString other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_table, _entry);

    /// <summary>The table's identity and the entry's, or <c>none</c>.</summary>
    public override string ToString() => IsNone ? "none" : $"{Table}:{Entry}";
}
