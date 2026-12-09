using System.Buffers.Binary;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A server's key for connect tokens: <see cref="Length"/> secret bytes that a server is given and the game's backend
/// keeps, with which the backend makes each player it lets in a <see cref="NetToken"/>.
/// </summary>
/// <remarks>
/// A server given a key (<see cref="GameNetwork.Serve"/>, <see cref="GameNetwork.Host"/>) takes only players with a token
/// made with it. Keep it out of the game a player has: whoever has the key lets in whoever they like. A token made with
/// the key lets a player into any server that has it, so give each server its own key where a player must join only
/// the one they were sent to.
/// </remarks>
public sealed class NetKey
{
    /// <summary>How long a key is, in bytes.</summary>
    public const int Length = 32;

    private readonly byte[] _bytes;

    private NetKey(byte[] bytes) => _bytes = bytes;

    /// <summary>The key's bytes, read by the engine as they are.</summary>
    internal ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>A new key, its bytes drawn at random from the platform.</summary>
    /// <exception cref="AbyssException">The platform gives no random bytes.</exception>
    public static unsafe NetKey Generate()
    {
        byte[] bytes = new byte[Length];
        fixed (byte* pointer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_random_fill(pointer, Length));
        }

        return new NetKey(bytes);
    }

    /// <summary>The key of <paramref name="bytes"/>, <see cref="Length"/> of them: one kept from <see cref="Generate"/>.</summary>
    /// <exception cref="ArgumentException">There are not <see cref="Length"/> bytes.</exception>
    public static NetKey FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length)
        {
            throw new ArgumentException($"A key is {Length} bytes long, not {bytes.Length}.", nameof(bytes));
        }

        return new NetKey(bytes.ToArray());
    }

    /// <summary>A copy of the key's bytes, to keep and give <see cref="FromBytes"/> later.</summary>
    public byte[] ToArray() => (byte[])_bytes.Clone();

    /// <summary>What it is, never its bytes: a key written in a log is a key anybody could use.</summary>
    public override string ToString() => nameof(NetKey);
}

/// <summary>
/// A connect token: what lets a player join a server that takes only the players the game's backend lets in. The backend
/// makes it (<see cref="Create"/>) and hands it to the player, who joins with it (<see cref="GameNetwork.Join"/>).
/// </summary>
/// <remarks>
/// <para>
/// Part of a token is sealed with the server's <see cref="NetKey"/>, so only a server with the key reads it and nobody
/// changes it unseen: the player's account and the backend's data, which the server reads as the player joins
/// (<see cref="NetServer.AccountOf"/>, <see cref="NetServer.TokenDataOf"/>), and the keys the connection is encrypted
/// with. A token is good until it <see cref="Expires"/>, and for one seat: once it took one, it is spent until then,
/// though its player leaves.
/// </para>
/// <para>
/// A backend written in another language makes tokens as the manual's Multiplayer pages describe them, with any
/// XChaCha20-Poly1305.
/// </para>
/// </remarks>
public sealed class NetToken
{
    /// <summary>How long a token is, in bytes.</summary>
    public const int Length = AbyssFfi.NetTokenLength;

    /// <summary>The most bytes of the backend's own a token carries to the server.</summary>
    public const int MaxData = 256;

    /// <summary>What a token begins with: that it is one, and its format.</summary>
    private static ReadOnlySpan<byte> Format => "ABT1"u8;

    private readonly byte[] _bytes;

    private NetToken(byte[] bytes) => _bytes = bytes;

    /// <summary>The token's bytes, as the player gives them to the server.</summary>
    internal ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>When it stops letting a player in: a server refuses it from then on.</summary>
    public DateTimeOffset Expires => DateTimeOffset.FromUnixTimeSeconds((long)Math.Min(BinaryPrimitives.ReadUInt64BigEndian(_bytes.AsSpan(4)), (ulong)DateTimeOffset.MaxValue.ToUnixTimeSeconds()));

    /// <summary>
    /// Makes a token for a server with <paramref name="key"/>, letting in the player whose <paramref name="account"/> the
    /// backend names, carrying <paramref name="data"/> to the server, good for <paramref name="lifetime"/> from now.
    /// </summary>
    /// <param name="key">The server's key.</param>
    /// <param name="lifetime">How long it lets the player in: long enough for the player to have it and join, and for the server's clock to differ from this one's; a minute, say.</param>
    /// <param name="account">The backend's number for the player, which the server reads as it joins; 0 for none.</param>
    /// <param name="data">What else the server is to know of the player: a team, a match, a name; <see cref="MaxData"/> bytes at most.</param>
    /// <exception cref="ArgumentOutOfRangeException">A lifetime not more than nothing.</exception>
    /// <exception cref="ArgumentException">More than <see cref="MaxData"/> bytes of data.</exception>
    /// <exception cref="AbyssException">The platform gives no random bytes.</exception>
    public static unsafe NetToken Create(NetKey key, TimeSpan lifetime, ulong account = 0, ReadOnlySpan<byte> data = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);
        if (data.Length > MaxData)
        {
            throw new ArgumentException($"A token carries {MaxData} bytes of data at most, not {data.Length}.", nameof(data));
        }

        ulong expires = checked((ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (ulong)Math.Ceiling(lifetime.TotalSeconds));
        byte[] bytes = new byte[Length];
        fixed (byte* keyBytes = key.Bytes)
        fixed (byte* dataBytes = data)
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_make_token(keyBytes, NetKey.Length, account, dataBytes, (uint)data.Length, expires, output, Length));
        }

        return new NetToken(bytes);
    }

    /// <summary>The token of <paramref name="bytes"/>, as a backend handed them to the player.</summary>
    /// <exception cref="FormatException">They are no token: of another length or format.</exception>
    public static NetToken FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length || !bytes.StartsWith(Format))
        {
            throw new FormatException($"These {bytes.Length} bytes are no connect token, which is {Length} bytes beginning \"ABT1\".");
        }

        return new NetToken(bytes.ToArray());
    }

    /// <summary>A copy of the token's bytes, to hand the player and give <see cref="FromBytes"/> there.</summary>
    public byte[] ToArray() => (byte[])_bytes.Clone();

    /// <summary>What it is and when it expires, never its bytes: a token written in a log is a seat anybody could take.</summary>
    public override string ToString() => $"{nameof(NetToken)} until {Expires:u}";
}
