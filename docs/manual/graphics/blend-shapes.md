# Blend shapes

A blend shape is another shape of a model's mesh, such as a smile or a blink. The mesh draws as a mix of its shapes, each by a **weight** from 0 (none) to 1 (all). glTF calls them morph targets, and Blender calls them shape keys.

## Import blend shapes

Blend shapes import with a model's meshes from glTF and FBX files, with their names from the file. A mesh can have up to 256 shapes.

**Import Blend Shapes**, in the Geometry section of a model's import settings, is on by default. Turn it off for a model whose shapes your game doesn't use, to save memory. **Blend Shape Normals** sets how a shape changes the normals as it bends the surface:

| Choice | Description |
| --- | --- |
| **Import** | Uses the file's normals, and calculates any the file doesn't have. |
| **Calculate** | Calculates normals for every shape, using the mesh's **Smoothing Angle**. |
| **None** | Moves the vertices without changing the lighting. |

An FBX channel with in-betweens imports as one blend shape with one weight. A shape with a frame below 0 slides from -1 to 1 in the Inspector.

## Blend Shapes in the Inspector

An entity whose mesh has blend shapes carries a **Blend Shapes** component with a weight for each shape. The weights are saved with the scene. In a model instance, a changed weight is a prefab override.

## Blend shapes in code

The build writes a key for each blend shape of an addressable model, under the model's key (see [Models in code](models.md#models-in-code)). Set a weight by key through `world.BlendShapes(entity)`:

```csharp
BlendShapes face = world.BlendShapes(character);
face[Addresses.Models.Hero.BlendShapes.Smile] = 0.75f;
float smiling = face[Addresses.Models.Hero.BlendShapes.Smile];
```

`entity` can be the model's root or any entity inside it. The weight is set on every mesh at or under it that has the shape, so a head and teeth that each have a `Smile` smile together. If a shape is renamed or removed, every use of its key fails to build.

### By name

A model your game downloads has no keys, so set its shapes by name: `face["Smile"] = 1f`. Use `Has("Smile")` to check first, or `TrySet`, which sets the shape only where a mesh has it. A quoted name that matches a shape of a model in your project is a build error (ABYSS043) that names the key to use.

## Clips that play blend shapes

A model's own clips can move its blend shape weights. While a clip plays a mesh's weights, it overrides what your scripts set for that mesh. When the clip stops, the weights stay where it left them.

## Keying blend shapes

A clip can key a blend shape's weight on a curve, like any other value (see [Curves](../animation/clips.md#curves)):

1. Open the **Curve** list. It lists every blend shape of the meshes under the Animator, such as **Head · Smile**.
2. Pick a shape. The curve is added with a key at the playhead.

The curve sets the weight on every mesh at or under that node with a shape of that name. It wins over the model's own clip channel for the same shape.

## See also

- [Models](models.md)
- [Animation clips](../animation/clips.md)
- Scripting API: [BlendShapes](../../api/abyss.core.blendshapes.md), [BlendShapeKey](../../api/abyss.core.blendshapekey.md), [BlendShapeWeight](../../api/abyss.core.blendshapeweight.md), [World](../../api/abyss.core.world.md) (`BlendShapes`, `BlendShapeNames` and `BlendShapeRanges`)
