using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// Marks a component a server copies to its players: on each entity with <see cref="Networked"/>, a player's copy has it
/// as the server's has it, and keeps it so as the server changes it, adds it or takes it away.
/// </summary>
/// <remarks>
/// It crosses as its bytes, as a message does (<see cref="NetMessageAttribute"/>), so a field holding a number of this
/// running copy of the game alone (a <see cref="ProcessLocalAttribute"/> one, such as an <see cref="EntityRef"/>) reads
/// as something else on a player's. A player's own change to it stands until the server's next.
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class ReplicatedAttribute : Attribute;

/// <summary>
/// The engine's mark of an entity a server copies to its players, put on a prefab: every instance of it the server
/// builds while it plays is built on each player's too, and kept as the server has it - its Transform, this, and each
/// component marked <see cref="ReplicatedAttribute"/> - until the server despawns it. From <see cref="World.Networked"/>.
/// </summary>
/// <remarks>
/// What is copied is the instance's top entity's; the rest of the instance is the prefab's on every side. A player's
/// copies are despawned as its connection ends. Layout must match <c>abyss_core::net::replication::Networked</c>.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct Networked
{
    /// <summary>The server's number for it, the same in every copy of the game; 0 until the server first sends it.</summary>
    public ulong Id;

    /// <summary>The player it belongs to, as the server gave it (<see cref="NetServer.SetOwner"/>); none for nobody's.</summary>
    public NetPlayer Owner;
}

public sealed partial class World
{
    /// <summary>Component ids of the game's registered as <see cref="ReplicatedAttribute"/>, so one built again without it is no longer copied.</summary>
    private readonly HashSet<uint> _replicated = [];

    /// <summary>The engine's <see cref="Abyss.Core.Networked"/>, bound to this world.</summary>
    /// <exception cref="InvalidOperationException">The managed mirror and the engine disagree about its layout.</exception>
    public ComponentType<Networked> Networked() => EngineComponent<Networked>("Networked");

    /// <summary>Copies the component <paramref name="id"/> to a server's players where <typeparamref name="T"/> is marked <see cref="ReplicatedAttribute"/>, and no longer where it was and is not.</summary>
    private unsafe void Replicated<T>(uint id, string name)
    {
        if (typeof(T).IsDefined(typeof(ReplicatedAttribute), inherit: false))
        {
            _replicated.Add(id);
            Native.AbyssFfi.ThrowIfFailed(Native.AbyssFfi.abyss_net_replicate(_handle, id, GameNetwork.Fnv1a(name)));
        }
        else if (_replicated.Remove(id))
        {
            Native.AbyssFfi.ThrowIfFailed(Native.AbyssFfi.abyss_net_replicate(_handle, id, 0));
        }
    }
}
