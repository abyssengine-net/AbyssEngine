# NetInputAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a component as holding a player's controls for one fixed step, such as which way it steers and whether it jumps: set once a step by the game's input systems with [`GameNetwork.SetInput`](abyss.core.gamenetwork.md#setinputt), and read by its fixed systems from the entities the player controls.

```csharp
public sealed class NetInputAttribute : Attribute
```

## Remarks

An input system ([`AbyssSystemAttribute.Input`](abyss.core.abysssystemattribute.md#input), or [`Schedule.Input`](abyss.core.schedule.md#input)) reads the devices and sets the step's input; as the input systems end, the engine writes it into the component on every entity this player controls - each it owns ([`Networked.Owner`](abyss.core.networked.md#owner)), and each not networked - and zero where none was set that step. An entity another player owns reads zero. A game alone works the same, every entity its player's.

A player's game also sends each step's input to its server, numbered as the server numbers its steps, and the server writes it into the entities that player owns at its own step of the same number: so the server's fixed systems move each player's entities by that player's controls. A player's steps run ahead of the server's by as long as its input takes to arrive and two steps more, its fixed clock running up to a twentieth faster or slower to stay there. Where a step's input comes late or is lost, the server takes that player's last again.

The struct is to be `partial`, as the build makes it an [`INetInput`](abyss.core.inetinput.md), and at most 256 bytes. It holds what the player did, not what happened: a direction and a button, not a position. An [`EntityRef`](abyss.core.entityref.md) in it names, on the server, the server's entity of the player's copy it named, and none where that is not networked.
