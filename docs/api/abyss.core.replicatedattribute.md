# ReplicatedAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a component a server copies to its players: on each entity with [`Networked`](abyss.core.networked.md), a player's copy has it as the server's has it, and keeps it so as the server changes it, adds it or takes it away.

```csharp
public sealed class ReplicatedAttribute : Attribute
```

## Remarks

It crosses as its bytes, as a message does ([`NetMessageAttribute`](abyss.core.netmessageattribute.md)), but for an [`EntityRef`](abyss.core.entityref.md), which names on a player's the player's copy of the entity, or none where the entity is not networked. Another field holding a number of this running copy of the game alone (a [`ProcessLocalAttribute`](abyss.core.processlocalattribute.md) one, such as a [`MeshId`](abyss.core.meshid.md)) reads as something else on a player's. A player's own change to it stands until the server's next.
