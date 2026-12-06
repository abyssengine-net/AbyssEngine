using System.Buffers;

namespace Abyss.Core;

/// <summary>
/// A string's arguments packed as the engine reads them (<see cref="Localization.Pack"/>), in a buffer
/// of the caller's stack where they fit and one borrowed from the pool where they do not, given back as
/// it is disposed: what filling a string in every frame packs its arguments into, making nothing.
/// </summary>
internal ref struct PackedArguments
{
    /// <summary>How many bytes of the caller's stack it is given: a few arguments' names and numbers.</summary>
    public const int Room = 256;

    private byte[]? _rented;

    /// <summary>Packs <paramref name="arguments"/> into <paramref name="room"/>, or a buffer borrowed where they do not fit.</summary>
    public PackedArguments(ReadOnlySpan<LocalizedArgument> arguments, Span<byte> room)
    {
        int most = Localization.PackedLength(arguments);
        Span<byte> into = most <= room.Length ? room : (_rented = ArrayPool<byte>.Shared.Rent(most));
        Bytes = into[..Localization.Pack(arguments, into)];
    }

    /// <summary>The arguments, packed.</summary>
    public Span<byte> Bytes { get; }

    /// <summary>Gives back the buffer borrowed, where one was.</summary>
    public void Dispose()
    {
        if (_rented is not null)
        {
            ArrayPool<byte>.Shared.Return(_rented);
            _rented = null;
        }
    }
}
