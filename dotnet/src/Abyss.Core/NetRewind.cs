using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Where a player saw one of the server's entities as they set their inputs for a step: what <see cref="NetServer.SeenBy"/>
/// answers with, and a physics package checks a shot against.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 40)]
public readonly struct NetSeen
{
    // The engine's layout of an answer (abyss_core::net::rewind): the entity, three floats of place, four of turn.
    [FieldOffset(0)]
    private readonly ulong _entity;

    [FieldOffset(8)]
    private readonly Vector3 _position;

    [FieldOffset(20)]
    private readonly Quaternion _rotation;

    /// <summary>The entity.</summary>
    public ulong Entity => _entity;

    /// <summary>Where it was in the world, as the player saw it.</summary>
    public Vector3 Position => _position;

    /// <summary>How it was turned in the world, as the player saw it.</summary>
    public Quaternion Rotation => _rotation;
}

public sealed unsafe partial class GameNetwork
{
    /// <summary>What <see cref="LongestRewind"/> is until the game sets it, in seconds: the engine's own (abyss_core::net::rewind::LIMIT).</summary>
    private const float DefaultRewind = 0.6f;

    /// <summary>What <see cref="SeenBy"/> answered each player, by the player's number, with the inputs it was of.</summary>
    private readonly Dictionary<ulong, (ulong Inputs, NetSeen[] Seen, int Count)> _seen = [];

    /// <summary>How many times inputs were committed: what an answer of <see cref="SeenBy"/> is kept for.</summary>
    private ulong _inputsCommitted;

    private float _longestRewind = DefaultRewind;

    /// <summary>
    /// How far back, in seconds, a server checks where a player saw its entities (<see cref="NetServer.SeenBy"/>): a player
    /// whose screen was further behind is checked as if it were that far, and leads their aim by the rest. 0.6 by default,
    /// which a round trip of about 450 milliseconds reaches, with the tenth of a second every copy is shown behind its
    /// server. Kept across hosting, serving and joining.
    /// </summary>
    /// <remarks>
    /// Further back, a player with a slow connection hits a target that has been behind a wall on its own screen for longer.
    /// At 0 the server keeps nothing of where its entities were, for a game whose server never asks.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A value outside 0 to 2 seconds.</exception>
    public float LongestRewind
    {
        get => _longestRewind;
        set
        {
            if (!(value >= 0f && value <= 2f))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A server checks where its players saw its entities 0 to 2 seconds back.");
            }

            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_rewind_limit(_world.CheckedHandle, value));
            _longestRewind = value;
        }
    }

    /// <summary>The step's inputs were committed: what <see cref="SeenBy"/> answers changes with them.</summary>
    internal void InputsCommitted() => _inputsCommitted++;

    /// <summary>Where <paramref name="player"/> saw the server's entities; see <see cref="NetServer.SeenBy"/>.</summary>
    internal ReadOnlySpan<NetSeen> SeenBy(NetPlayer player)
    {
        if (!IsServer || player.IsNone)
        {
            return default;
        }

        if (_seen.TryGetValue(player.Id, out (ulong Inputs, NetSeen[] Seen, int Count) kept) && kept.Inputs == _inputsCommitted)
        {
            return kept.Seen.AsSpan(0, kept.Count);
        }

        // Asked once a step, on the engine's thread: a slice of a parallel system, which may not reach the world, finds
        // what an earlier system asked.
        ParallelBody.ThrowIfInside("NetServer.SeenBy");
        byte* bytes;
        uint length;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_seen_by(_world.CheckedHandle, player.Id, &bytes, &length));
        ReadOnlySpan<NetSeen> answer = MemoryMarshal.Cast<byte, NetSeen>(new ReadOnlySpan<byte>(bytes, (int)length));
        NetSeen[] seen = kept.Seen is { } array && array.Length >= answer.Length ? array : new NetSeen[Math.Max(answer.Length, 4)];
        answer.CopyTo(seen);
        _seen[player.Id] = (_inputsCommitted, seen, answer.Length);
        return seen.AsSpan(0, answer.Length);
    }

    /// <summary>Forgets what <see cref="SeenBy"/> answered: the network stopped.</summary>
    private void ForgetSeen() => _seen.Clear();
}
