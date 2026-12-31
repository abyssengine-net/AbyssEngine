# Field\<T\>

Class in `Abyss.Core`, from `Abyss.Core`.

A field of a component a tween moves, typed by the value it holds: `Fields.Transform.Translation` is a `Vector3`, a sprite's color a [`Color`](abyss.core.color.md). The engine's are in [`Fields`](abyss.core.fields.md), and a game's build writes its own components' beside them in the game's `Fields`, so a field that is none, or a value of the wrong type, is a build error.

```csharp
public sealed class Field<T> where T : unmanaged
```

## Type parameters

- `T`: What it holds: a number (`float`), a `Vector2`, `Vector3` or `Vector4`, a [`Color`](abyss.core.color.md), a `Quaternion` (a rotation, turned whole) or a [`UiLength`](abyss.core.uilength.md).

## Methods

### ToString

```csharp
public override string ToString()
```

Its names, as a clip's curves give them.
