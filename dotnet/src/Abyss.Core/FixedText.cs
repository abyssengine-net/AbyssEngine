using System.Runtime.CompilerServices;
using System.Text;

namespace Abyss.Core;

/// <summary>
/// What every fixed text does, over its bytes: a string's UTF-8, as much of the room as it takes, the
/// rest zero.
/// </summary>
internal static class FixedText
{
    /// <summary>Puts <paramref name="text"/> in <paramref name="room"/>, the rest zeroed.</summary>
    /// <exception cref="ArgumentException">It takes more bytes than there is room for, or holds a zero.</exception>
    internal static void Put(Span<byte> room, string? text)
    {
        room.Clear();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        if (text.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A fixed text cannot hold a null character, which is where it ends.", nameof(text));
        }

        int needed = Encoding.UTF8.GetByteCount(text);
        if (needed > room.Length)
        {
            throw new ArgumentException($"\"{text}\" takes {needed} bytes, and there is room for {room.Length}.", nameof(text));
        }

        Encoding.UTF8.GetBytes(text, room);
    }

    /// <summary>The text <paramref name="room"/> holds: its bytes up to the first zero.</summary>
    internal static string Get(ReadOnlySpan<byte> room)
    {
        int end = room.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? room : room[..end]);
    }

    /// <summary>How many bytes of <paramref name="room"/> the text takes.</summary>
    internal static int Used(ReadOnlySpan<byte> room)
    {
        int end = room.IndexOf((byte)0);
        return end < 0 ? room.Length : end;
    }
}

/// <summary>
/// Text of up to 32 bytes a struct holds in itself (an item's name in a data asset, a label in a
/// component), as plain data: its UTF-8 and zeros after. The Inspector shows a box to type in; a scene
/// and a data asset's file write it as text.
/// </summary>
/// <remarks>
/// Made from a string, <c>FixedText32 name = "Sword";</c>, read back with <see cref="ToString"/>. A string
/// over 32 bytes is refused, not cut: a letter outside ASCII takes two to four.
/// </remarks>
public struct FixedText32 : IEquatable<FixedText32>
{
    /// <summary>How many bytes of UTF-8 it has room for.</summary>
    public const int Capacity = 32;

    private Bytes _bytes;

    /// <summary>Holds <paramref name="text"/>.</summary>
    /// <exception cref="ArgumentException">It takes more than <see cref="Capacity"/> bytes, or holds a zero.</exception>
    public FixedText32(string? text) => FixedText.Put(_bytes, text);

    /// <summary>How many bytes the text takes.</summary>
    public readonly int Length => FixedText.Used(_bytes);

    /// <summary>Whether it holds nothing.</summary>
    public readonly bool IsEmpty => Length == 0;

    /// <summary>The text it holds.</summary>
    public override readonly string ToString() => FixedText.Get(_bytes);

    /// <summary>The text <paramref name="text"/> holds.</summary>
    public static implicit operator string(FixedText32 text) => text.ToString();

    /// <summary>Holds <paramref name="text"/>.</summary>
    /// <exception cref="ArgumentException">It takes more than <see cref="Capacity"/> bytes, or holds a zero.</exception>
    public static implicit operator FixedText32(string? text) => new(text);

    /// <inheritdoc/>
    public readonly bool Equals(FixedText32 other) => ((ReadOnlySpan<byte>)_bytes).SequenceEqual(other._bytes);

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is FixedText32 other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode()
    {
        var hash = default(HashCode);
        hash.AddBytes(_bytes);
        return hash.ToHashCode();
    }

    /// <summary>Whether two hold the same text.</summary>
    public static bool operator ==(FixedText32 left, FixedText32 right) => left.Equals(right);

    /// <summary>Whether two hold other text.</summary>
    public static bool operator !=(FixedText32 left, FixedText32 right) => !left.Equals(right);

    /// <summary>Its room, inline.</summary>
    [InlineArray(Capacity)]
    private struct Bytes
    {
        private byte _first;
    }
}

/// <summary>
/// Text of up to 64 bytes a struct holds in itself (an item's name in a data asset, a label in a
/// component), as plain data: its UTF-8 and zeros after. The Inspector shows a box to type in; a scene
/// and a data asset's file write it as text.
/// </summary>
/// <remarks>
/// Made from a string, <c>FixedText64 name = "Sword";</c>, read back with <see cref="ToString"/>. A string
/// over 64 bytes is refused, not cut: a letter outside ASCII takes two to four.
/// </remarks>
public struct FixedText64 : IEquatable<FixedText64>
{
    /// <summary>How many bytes of UTF-8 it has room for.</summary>
    public const int Capacity = 64;

    private Bytes _bytes;

    /// <summary>Holds <paramref name="text"/>.</summary>
    /// <exception cref="ArgumentException">It takes more than <see cref="Capacity"/> bytes, or holds a zero.</exception>
    public FixedText64(string? text) => FixedText.Put(_bytes, text);

    /// <summary>How many bytes the text takes.</summary>
    public readonly int Length => FixedText.Used(_bytes);

    /// <summary>Whether it holds nothing.</summary>
    public readonly bool IsEmpty => Length == 0;

    /// <summary>The text it holds.</summary>
    public override readonly string ToString() => FixedText.Get(_bytes);

    /// <summary>The text <paramref name="text"/> holds.</summary>
    public static implicit operator string(FixedText64 text) => text.ToString();

    /// <summary>Holds <paramref name="text"/>.</summary>
    /// <exception cref="ArgumentException">It takes more than <see cref="Capacity"/> bytes, or holds a zero.</exception>
    public static implicit operator FixedText64(string? text) => new(text);

    /// <inheritdoc/>
    public readonly bool Equals(FixedText64 other) => ((ReadOnlySpan<byte>)_bytes).SequenceEqual(other._bytes);

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is FixedText64 other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode()
    {
        var hash = default(HashCode);
        hash.AddBytes(_bytes);
        return hash.ToHashCode();
    }

    /// <summary>Whether two hold the same text.</summary>
    public static bool operator ==(FixedText64 left, FixedText64 right) => left.Equals(right);

    /// <summary>Whether two hold other text.</summary>
    public static bool operator !=(FixedText64 left, FixedText64 right) => !left.Equals(right);

    /// <summary>Its room, inline.</summary>
    [InlineArray(Capacity)]
    private struct Bytes
    {
        private byte _first;
    }
}

/// <summary>
/// Text of up to 128 bytes a struct holds in itself (an item's name in a data asset, a label in a
/// component), as plain data: its UTF-8 and zeros after. The Inspector shows a box to type in; a scene
/// and a data asset's file write it as text.
/// </summary>
/// <remarks>
/// Made from a string, <c>FixedText128 name = "Sword";</c>, read back with <see cref="ToString"/>. A string
/// over 128 bytes is refused, not cut: a letter outside ASCII takes two to four.
/// </remarks>
public struct FixedText128 : IEquatable<FixedText128>
{
    /// <summary>How many bytes of UTF-8 it has room for.</summary>
    public const int Capacity = 128;

    private Bytes _bytes;

    /// <summary>Holds <paramref name="text"/>.</summary>
    /// <exception cref="ArgumentException">It takes more than <see cref="Capacity"/> bytes, or holds a zero.</exception>
    public FixedText128(string? text) => FixedText.Put(_bytes, text);

    /// <summary>How many bytes the text takes.</summary>
    public readonly int Length => FixedText.Used(_bytes);

    /// <summary>Whether it holds nothing.</summary>
    public readonly bool IsEmpty => Length == 0;

    /// <summary>The text it holds.</summary>
    public override readonly string ToString() => FixedText.Get(_bytes);

    /// <summary>The text <paramref name="text"/> holds.</summary>
    public static implicit operator string(FixedText128 text) => text.ToString();

    /// <summary>Holds <paramref name="text"/>.</summary>
    /// <exception cref="ArgumentException">It takes more than <see cref="Capacity"/> bytes, or holds a zero.</exception>
    public static implicit operator FixedText128(string? text) => new(text);

    /// <inheritdoc/>
    public readonly bool Equals(FixedText128 other) => ((ReadOnlySpan<byte>)_bytes).SequenceEqual(other._bytes);

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is FixedText128 other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode()
    {
        var hash = default(HashCode);
        hash.AddBytes(_bytes);
        return hash.ToHashCode();
    }

    /// <summary>Whether two hold the same text.</summary>
    public static bool operator ==(FixedText128 left, FixedText128 right) => left.Equals(right);

    /// <summary>Whether two hold other text.</summary>
    public static bool operator !=(FixedText128 left, FixedText128 right) => !left.Equals(right);

    /// <summary>Its room, inline.</summary>
    [InlineArray(Capacity)]
    private struct Bytes
    {
        private byte _first;
    }
}

/// <summary>
/// Text of up to 256 bytes a struct holds in itself (an item's name in a data asset, a label in a
/// component), as plain data: its UTF-8 and zeros after. The Inspector shows a box to type in; a scene
/// and a data asset's file write it as text.
/// </summary>
/// <remarks>
/// Made from a string, <c>FixedText256 name = "Sword";</c>, read back with <see cref="ToString"/>. A string
/// over 256 bytes is refused, not cut: a letter outside ASCII takes two to four.
/// </remarks>
public struct FixedText256 : IEquatable<FixedText256>
{
    /// <summary>How many bytes of UTF-8 it has room for.</summary>
    public const int Capacity = 256;

    private Bytes _bytes;

    /// <summary>Holds <paramref name="text"/>.</summary>
    /// <exception cref="ArgumentException">It takes more than <see cref="Capacity"/> bytes, or holds a zero.</exception>
    public FixedText256(string? text) => FixedText.Put(_bytes, text);

    /// <summary>How many bytes the text takes.</summary>
    public readonly int Length => FixedText.Used(_bytes);

    /// <summary>Whether it holds nothing.</summary>
    public readonly bool IsEmpty => Length == 0;

    /// <summary>The text it holds.</summary>
    public override readonly string ToString() => FixedText.Get(_bytes);

    /// <summary>The text <paramref name="text"/> holds.</summary>
    public static implicit operator string(FixedText256 text) => text.ToString();

    /// <summary>Holds <paramref name="text"/>.</summary>
    /// <exception cref="ArgumentException">It takes more than <see cref="Capacity"/> bytes, or holds a zero.</exception>
    public static implicit operator FixedText256(string? text) => new(text);

    /// <inheritdoc/>
    public readonly bool Equals(FixedText256 other) => ((ReadOnlySpan<byte>)_bytes).SequenceEqual(other._bytes);

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is FixedText256 other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode()
    {
        var hash = default(HashCode);
        hash.AddBytes(_bytes);
        return hash.ToHashCode();
    }

    /// <summary>Whether two hold the same text.</summary>
    public static bool operator ==(FixedText256 left, FixedText256 right) => left.Equals(right);

    /// <summary>Whether two hold other text.</summary>
    public static bool operator !=(FixedText256 left, FixedText256 right) => !left.Equals(right);

    /// <summary>Its room, inline.</summary>
    [InlineArray(Capacity)]
    private struct Bytes
    {
        private byte _first;
    }
}
