using System.Reflection;
using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// Marks a component a server copies to its players: on each entity with <see cref="Networked"/>, a player's copy has it
/// as the server's has it, and keeps it so as the server changes it, adds it or takes it away.
/// </summary>
/// <remarks>
/// It crosses as its bytes, as a message does (<see cref="NetMessageAttribute"/>), but for an <see cref="EntityRef"/>,
/// which names on a player's the player's copy of the entity, or none where the entity is not networked. Another field
/// holding a number of this running copy of the game alone (a <see cref="ProcessLocalAttribute"/> one, such as a
/// <see cref="MeshId"/>) reads as something else on a player's. A player's own change to it stands until the server's next.
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class ReplicatedAttribute : Attribute
{
    /// <summary>
    /// Whether only the player that predicts an entity is sent it (<see cref="NetMovement.Predicted"/>): what that player's
    /// game runs its steps again from, such as a velocity, which no other player needs.
    /// </summary>
    /// <remarks>
    /// It is written into the player's copy as a correction puts the copy right, and is never compared with the copy's
    /// own: a step run again need not give it to the last digit, and what goes wrong in it shows in the copy's Transform
    /// a step later. Every other player's copy keeps its own.
    /// </remarks>
    public bool PredictionOnly { get; set; }
}

/// <summary>
/// The engine's mark of an entity a server copies to its players. On a prefab's top entity, every instance of it the
/// server builds while it plays is built on each player's too; on an entity placed in a scene, each player's entity at
/// the same place follows the server's. Each is kept as the server has it - its Transform, this, and each component
/// marked <see cref="ReplicatedAttribute"/> - until the server despawns it. From <see cref="World.Networked"/>.
/// </summary>
/// <remarks>
/// On an entity under a prefab's top, such as a tank's turret, it makes that part copied too, with its own
/// <see cref="Owner"/> and <see cref="Movement"/>; the rest of the instance is the prefab's on every side. A player's
/// copies are despawned as its connection ends. Layout must match <c>abyss_core::net::replication::Networked</c>.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct Networked
{
    /// <summary>The server's number for it, the same in every copy of the game; 0 until the server first sends it.</summary>
    public ulong Id;

    /// <summary>The player it belongs to, as the server gave it (<see cref="NetServer.SetOwner"/>); none for nobody's.</summary>
    public NetPlayer Owner;

    /// <summary>Who moves it, and so whose Transform of it every copy follows. Set on the prefab, in the Inspector.</summary>
    public NetMovement Movement;
}

/// <summary>Who moves a <see cref="Networked"/> entity: its <see cref="Networked.Movement"/>.</summary>
public enum NetMovement : byte
{
    /// <summary>The server: its owner's copy is where the server has it, a little behind, like every other.</summary>
    Server,

    /// <summary>
    /// Its owner: the owner's copy keeps the Transform the owner's systems give it, which is sent to the server and from
    /// there to everyone else. At once for its owner, and as the owner says: a cheat can put it anywhere.
    /// </summary>
    Owner,

    /// <summary>
    /// The server, and its owner's game ahead of it: the owner's copy moves at once by the owner's inputs, run by the
    /// fixed systems marked <see cref="AbyssSystemAttribute.Predicted"/>, and is put where the server has it as the
    /// server's state of each step comes back, its steps since run again.
    /// </summary>
    Predicted,
}

public sealed partial class World
{
    /// <summary>Component ids of the game's registered as <see cref="ReplicatedAttribute"/>, so one built again without it is no longer copied.</summary>
    private readonly HashSet<uint> _replicated = [];

    /// <summary>The engine's <see cref="Abyss.Core.Networked"/>, bound to this world.</summary>
    /// <exception cref="InvalidOperationException">The managed mirror and the engine disagree about its layout.</exception>
    public ComponentType<Networked> Networked() => EngineComponent<Networked>("Networked");

    /// <summary>
    /// Copies the component <paramref name="id"/> to a server's players where <typeparamref name="T"/> is marked
    /// <see cref="ReplicatedAttribute"/>, each of its <paramref name="fields"/> a hint says names an entity crossing as that
    /// entity; and no longer where it was and is not.
    /// </summary>
    private unsafe void Replicated<T>(uint id, string name, ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints)
    {
        if (typeof(T).GetCustomAttribute<ReplicatedAttribute>(inherit: false) is { } replicated)
        {
            _replicated.Add(id);
            uint[] entities = EntityOffsets(fields, hints);
            byte predictionOnly = replicated.PredictionOnly ? (byte)1 : (byte)0;
            fixed (uint* offsets = entities)
            {
                Native.AbyssFfi.ThrowIfFailed(Native.AbyssFfi.abyss_net_replicate(_handle, id, GameNetwork.Fnv1a(name), offsets, (uint)entities.Length, predictionOnly));
            }
        }
        else if (_replicated.Remove(id))
        {
            Native.AbyssFfi.ThrowIfFailed(Native.AbyssFfi.abyss_net_replicate(_handle, id, 0, null, 0, 0));
        }
    }

    /// <summary>The byte offsets of the <paramref name="fields"/> a hint says name an entity: what crosses a network as the entity.</summary>
    private static uint[] EntityOffsets(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints)
    {
        var entities = new List<uint>();
        foreach (FieldHint hint in hints)
        {
            foreach (ComponentFieldSpec field in fields)
            {
                if (hint.Entity && field.Name == hint.Field)
                {
                    entities.Add((uint)field.Offset);
                }
            }
        }

        return [.. entities];
    }
}
