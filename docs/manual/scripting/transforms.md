# Transforms and parents

An entity's `Transform` holds its position, rotation and scale, relative to its parent.

## Transform

| Property | Description |
| --- | --- |
| **Position** | X, Y and Z, relative to the parent, or to the world if there's no parent. |
| **Rotation** | Three angles in degrees, about X, Y and Z. |
| **Scale** | The size along each of the entity's own axes. 1 is its natural size. |

The rotation applies about Z first, then X, then Y, each about the world's axes. It's stored as a quaternion, so the angles you read back can differ from the ones you typed and still mean the same rotation. A Transform is optional. Components that need one, such as a mesh or a light, bring one when you add them.

## A Transform in code

In C#, `Transform` is a struct laid out like Bevy's. `world.Transform()` gives its component type.

| Member | Description |
| --- | --- |
| `Translation` | The position, relative to the parent, as a `Vector3`. |
| `Rotation` | The rotation as a `Quaternion`. |
| `Scale` | The scale along each axis, as a `Vector3`. |
| `TranslationX`, `RotationX`, `ScaleX` and the rest | One part at a time, to read or set. |
| `RotationSimd` | The rotation as Bevy holds it, a `Vector128<float>` of x, y, z and w. |
| `Transform.Identity` | At the origin, unrotated, at scale 1. |

A zeroed `Transform` has no size, so fill spawned transforms with `Transform.Identity` (see [Spawning entities](systems.md#spawning-entities)).

`Translation`, `Rotation` and `Scale` are the `System.Numerics` types, so their math works on them directly. `Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll)`, in radians, turns in the same order as the Inspector's angles, with Y as yaw, X as pitch and Z as roll.

```csharp
transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, spinner.Angle);
transform.Translation += direction * speed * context.DeltaTime;
```

Between frames, such as in a flow, use `world.ReadTransform(entity)`, which returns null if there's none, and `world.WriteTransform(entity, transform)`.

## World positions

Each entity with a Transform also has a `GlobalTransform`, its place in the world, and `world.GlobalTransform()` gives its component type. Bevy works it out after your frame's systems have run. Read it, but don't write it. It's a matrix with the world position in `TranslationX`, `TranslationY` and `TranslationZ`, and rotation and scale combined in `AxisX`, `AxisY` and `AxisZ`.

`WorldSpace` reads the rest out of it, with the same numbers as Bevy's `to_scale_rotation_translation`. `WorldSpace.Rotation(global)` is how the entity is turned in the world, `WorldSpace.Scale(global)` how large it is, `WorldSpace.Position(global)` where it is, and `WorldSpace.Decompose` gives all three:

```csharp
Quaternion aim = WorldSpace.Rotation(muzzle);
Vector3 ahead = Vector3.Transform(-Vector3.UnitZ, aim);
```

A matrix only records that an entity is mirrored, not on which axis, so a mirrored entity reads back with a negative X scale and a rotation that makes up for it. Under a parent scaled unevenly, a turned child is skewed, and its rotation is a close one.

### The same frame's positions

A system that reads `GlobalTransform` sees positions from the end of the last frame. When it needs positions another system set this frame, add the engine's `ResolveTransforms` between them:

```csharp
Following.AddLead(schedule, world.Transform(), world.Component<Leader>());   // writes Transform
schedule.AddHosted(EngineSystems.ResolveTransforms);                         // works out GlobalTransform now
Following.AddAim(schedule, world.GlobalTransform(), world.Component<Turret>());   // reads it
```

It recomputes every entity each time, moved or not (see [Performance](performance.md#transforms)).

## Parents and children

An entity's parent is Bevy's `ChildOf` component on it. Moving, switching off or despawning a parent does the same to everything under it, and `world.IsActiveInHierarchy(entity)` says whether an entity and everything above it are on. A child is in its parent's scene (see [Entities and scenes in code](../concepts/scenes-and-prefabs.md#entities-and-scenes-in-code)). Hiding a parent with `world.SetVisibility` hides the children set to inherit, and systems still update hidden entities.

### Setting a parent in code

A system sets parents with commands, and declares `.AndReparent`:

```csharp
context.Commands.SetParent(sword, hand);
context.Commands.ClearParent(arrow);
```

Both also take spans. The child keeps its Transform values, which are now relative to the new parent, so it moves in the world unless you also set its Transform. `Instantiate(prefab, position, rotation, parent: hand)` places an instance under a parent.

### Reading parents

Between frames, `world.ParentOf(entity)` returns the parent, or null. A system queries `world.LayoutOf("ChildOf").Read()` and reads the parents with `chunk.GetReadOnlySpan<ulong>(column)`. Parents change only through commands, so the layout refuses `Write()`.

### Reading children

Between frames, `world.ChildrenOf(entity)` returns the entities under it, in Hierarchy order. A system takes each entity's children as a `ChildrenView`, passed `world.Children()`:

```csharp
[AbyssSystem]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Count(ref Squad squad, ChildrenView children)
{
    squad.Members = children.Count;
}
```

A view has `Count`, an indexer, `AsSpan()` and `foreach`, and works in a parallel system too. By hand, use the term `world.Children().Read()` and `chunk.GetChildren(column)`. A system that takes children sees only entities that have some. Children are read-only.

### Names

An entity's name is Bevy's `Name` component. Between frames, `world.EntityName(entity)` reads it, or returns null, and `world.SetEntityName(entity, name)` sets it. A system takes each entity's name as a `NameView`, passed `world.Name()`, and sees only named entities:

```csharp
[AbyssSystem]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Rally(ref Squad squad, NameView name) => squad.IsCaptain = name.Is("Captain");
```

`Is` compares the name with a string, or with UTF-8 such as `"Captain"u8`, without making a string. By hand, use the term `world.Name().Read()` and `chunk.GetNames(column)`. A system names an entity with `context.Commands.SetName(entity, name)` and declares `.AndSetName`. An empty name removes it.

## In the Scripting API

- [Transform](../../api/abyss.core.transform.md) and [GlobalTransform](../../api/abyss.core.globaltransform.md): an entity's place relative to its parent, and in the world.
- [WorldSpace](../../api/abyss.core.worldspace.md): `Rotation`, `Scale`, `Position` and `Decompose` of a GlobalTransform.
- [EngineSystems](../../api/abyss.core.enginesystems.md): `ResolveTransforms`.
- [CommandBuffer](../../api/abyss.core.commandbuffer.md): `SetParent`, `ClearParent` and `SetName`.
- [World](../../api/abyss.core.world.md): `ReadTransform`, `WriteTransform`, `ParentOf`, `ChildrenOf`, `EntityName` and `SetActive`.
- [ChildrenView](../../api/abyss.core.childrenview.md) and [NameView](../../api/abyss.core.nameview.md): an entity's children and name in a system.

## See also

- [Systems and schedules](systems.md)
- [The Hierarchy](../editor/hierarchy.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
