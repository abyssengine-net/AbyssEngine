# ReplicatedAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a component a server copies to its players: on each entity with [`Networked`](abyss.core.networked.md), a player's copy has it as the server's has it, and keeps it so as the server changes it, adds it or takes it away.

```csharp
public sealed class ReplicatedAttribute : Attribute
```

## Remarks

It crosses as its bytes, as a message does ([`NetMessageAttribute`](abyss.core.netmessageattribute.md)), but for an [`EntityRef`](abyss.core.entityref.md), which names on a player's the player's copy of the entity, or none where the entity is not networked. Another field holding a number of this running copy of the game alone (a [`ProcessLocalAttribute`](abyss.core.processlocalattribute.md) one, such as a [`MeshId`](abyss.core.meshid.md)) reads as something else on a player's. A player's own change to it stands until the server's next.

## Properties

### PredictionOnly

```csharp
public bool PredictionOnly { get; set; }
```

Whether only the player that predicts an entity is sent it ([`NetMovement.Predicted`](abyss.core.netmovement.md)): what that player's game runs its steps again from, such as a velocity, which no other player needs.

It is written into the player's copy as a correction puts the copy right, and is never compared with the copy's own: a step run again need not give it to the last digit, and what goes wrong in it shows in the copy's Transform a step later. Every other player's copy keeps its own.
