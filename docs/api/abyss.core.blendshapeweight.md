# BlendShapeWeight

Struct in `Abyss.Core`, from `Abyss.Core`.

One blend shape's weight, an item of the engine's list `BlendShapes`: how much of the shape a model's mesh is drawn with. A node of a model whose mesh has blend shapes — glTF's morph targets, Blender's shape keys — carries the list, a weight for each shape in the mesh's order.

```csharp
public struct BlendShapeWeight
```

## Remarks

Set by its shape's key through [`World.BlendShapes`](abyss.core.world.md#blendshapes) rather than by its place: `world.BlendShapes(face)[Addresses.Face.BlendShapes.Smile] = 1f`. A clip of the model that plays its weights writes them here as it plays, and wins over a script for the shapes it plays, as it does for the transforms it moves.

## Fields

### Weight

```csharp
public float Weight
```

How much of the shape the mesh is drawn with: 0 none of it, 1 all of it; a script can go on past either.
