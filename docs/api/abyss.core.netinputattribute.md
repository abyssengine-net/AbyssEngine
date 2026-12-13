# NetInputAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a component as holding a player's controls for one fixed step, such as which way it steers and whether it jumps: set once a step by the game's input systems with [`GameNetwork.SetInput`](abyss.core.gamenetwork.md#setinputt), and read by its fixed systems from the entities the player controls.

```csharp
public sealed class NetInputAttribute : Attribute
```

## Remarks

An input system ([`AbyssSystemAttribute.Input`](abyss.core.abysssystemattribute.md#input), or [`Schedule.Input`](abyss.core.schedule.md#input)) reads the devices and sets the step's input; as the input systems end, the engine writes it into the component on every entity this player controls - each it owns ([`Networked.Owner`](abyss.core.networked.md#owner)), and each not networked - and zero where none was set that step. An entity another player owns reads zero. A game alone works the same, every entity its player's.

The struct is to be `partial`, as the build makes it an [`INetInput`](abyss.core.inetinput.md), and at most 256 bytes. It holds what the player did, not what happened: a direction and a button, not a position.
