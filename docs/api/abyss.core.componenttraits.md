# ComponentTraits

Enum in `Abyss.Core`, from `Abyss.Core`.

What a caller has to know about a component before touching it, as [`World.TraitsOf`](abyss.core.world.md#traitsof) reports it: the engine's `COMPONENT_IS_*` bits, unchanged.

```csharp
public enum ComponentTraits : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | None of the below - or the id names nothing. |
| `Rust` | 1 | The component has a Rust type: the engine's, Bevy's or a plugin's. Rust systems see a write only through Bevy's change ticks, so a query and a schedule publish a write from C\# by this bit. |
| `PlainData` | 2 | A value of it can be made from bytes: zeroed at a spawn, carried by a command buffer, or written as a whole row through [`Chunk.GetSpan`](abyss.core.chunk.md#getspant). Everything declared from C\#, and the engine's own; never Bevy's or a plugin's, which hold handles, enums and strings. |
| `Engine` | 4 | One of the components the engine declares itself. |
| `Computed` | 8 | Bevy or a plugin works it out (`GlobalTransform`, `ViewVisibility`, `Aabb`, anything marked `#[reflect(Computed)]`): a scene leaves it out, and the inspector does not let it be edited. |
| `CanBeAdded` | 16 | It can be put on an entity with a starting value through [`World.AddComponent`](abyss.core.world.md#addcomponent): always for plain data, zeroed; for Bevy's and a plugin's where it registers `#[reflect(Component, Default)]`. |
| `Partial` | 32 | Part of it is out of reach of its fields and choices: a list, a handle, a string, or an enum that can hold an entity. Other enums are kept whole, as a [`ComponentChoice`](abyss.core.componentchoice.md). |
| `SerializesAllFields` | 64 | A scene writes every field of it, even one a load would give the same: marked `#[reflect(SerializeAllFields)]` in Rust, or [`SerializeAllFieldsAttribute`](abyss.core.serializeallfieldsattribute.md) in C\#. |
| `List` | 128 | A list declared with [`AbyssListAttribute`](abyss.core.abysslistattribute.md): each entity's holds as many items as it needs, read and written through [`World.ReadList`](abyss.core.world.md#readlist) and its kind, never as the component's bytes. |
