# Blend shapes

A blend shape is another shape of a model's mesh, such as a smile or a blink. The mesh draws as a mix of its shapes, each by a **weight** from 0 (none) to 1 (all). glTF calls them morph targets, and Blender calls them shape keys.

## Import blend shapes

Blend shapes import with a model's meshes from glTF and FBX files. OBJ files have none. Each shape keeps its name from the file:

- A glTF shape takes its name from the mesh's `targetNames`, which Blender writes. Otherwise it uses its exporter's name for the shape's data, or `Shape0`, `Shape1` and so on.
- An FBX shape is named after its blend shape channel.

A shape starts at the weight the file gives it. A mesh can have up to 256 shapes, and each in-between frame counts as one. The import keeps the first shapes that fit, and the log says how many it left out.

**Import Blend Shapes**, in the Geometry section of a model's import settings, is on by default. Turn it off for a model whose shapes your game doesn't use, to save memory. Clip channels that move the shapes are left out too. The model's Inspector shows how many blend shapes each mesh has.

### Blend shape normals

**Blend Shape Normals**, under Import Blend Shapes, sets how a shape changes the normals as it bends the surface:

| Choice | Description |
| --- | --- |
| **Import** | Uses the file's normals, and calculates any the file doesn't have. When **Normals** is **Calculate**, every shape's are calculated. |
| **Calculate** | Calculates normals for every shape. |
| **None** | Moves the vertices without changing the lighting. |

Calculated shape normals use the mesh's **Smoothing Angle**, so smooth and sharp edges stay that way as the shape bends.

### In-betweens

An FBX blend shape channel can hold in-betweens, which are shapes it passes through on the way to its full shape at 1. An in-between at 0.5 can arch a brow before it lifts. One at -1 lets a single channel take a mouth from sad at -1 to happy at 1. Maya and 3ds Max write them this way.

Such a channel imports as one blend shape with one weight. Between frames, the mesh moves straight from one shape to the next. A shape with a frame below 0 slides from -1 to 1 in the Inspector. Other shapes slide from 0 to 1.

## Blend Shapes in the Inspector

An entity whose mesh has blend shapes carries a **Blend Shapes** component with a weight for each shape. Drag a slider or type a number to see the mesh change in the Scene view. A mesh with more than eight shapes has a search box above its weights.

The weights are saved with the scene. In a model instance, a changed weight is a prefab override, which **Revert** undoes.

## Blend shapes in code

The build writes a key for each blend shape of an addressable model, under the model's key (see [Models in code](models.md#models-in-code)). Set a weight by key through `world.BlendShapes(entity)`:

```csharp
BlendShapes face = world.BlendShapes(character);
face[Addresses.Models.Hero.BlendShapes.Smile] = 0.75f;
face[Addresses.Models.Hero.BlendShapes.Blink] = blinking ? 1f : 0f;
float smiling = face[Addresses.Models.Hero.BlendShapes.Smile];
```

`entity` can be the model's root or any entity inside it. The weight is set on every mesh at or under it that has the shape. A character whose head and teeth are separate meshes, each with a `Smile`, smiles with both.

Keys are checked at build time. If a shape is renamed or removed, every use of its key fails to build.

Weights outside 0 to 1 work. 1.5 pushes a shape further than it was made, and a negative weight pushes it the other way. `world.BlendShapeRanges(entity)` gives the range each shape's frames cover.

### By name

A model your game downloads has no keys, so set its shapes by name: `face["Smile"] = 1f`. A quoted name that matches a shape of a model in your project is a build error (ABYSS043) that names the key to use. Use `Has("Smile")` to check first, or `TrySet`, which sets the shape only where a mesh has it and returns whether one did.

Setting or reading a shape that no mesh at or under the entity has throws an `ArgumentException`.

## Clips that play blend shapes

A model's own clips can move its blend shape weights, from a glTF weights channel or an FBX Deform Percent. They play along with the bones, and the Blend Shapes component shows the weights they play.

While a clip plays a mesh's weights, the clip overrides what your scripts set for every shape of that mesh. When the clip stops, the weights stay where it left them.

## Keying blend shapes

A clip can key a blend shape's weight on a curve, like any other value (see [Curves](../animation/clips.md#curves)):

1. Open the **Curve** list. Below the component fields, it lists every blend shape of the meshes under the Animator, by node and shape, such as **Head · Smile**.
2. Pick a shape. The curve is added with a key at the playhead.

As the clip plays, the curve sets the weight on every mesh at or under that node with a shape of that name. A curve wins over the model's own clip channel for the same shape.

While the Animation window follows an Animator with one of its clip files selected, the meshes show the clip's weights at the playhead. The Blend Shapes component and the saved scene keep your own weights.

## See also

- [Models](models.md)
- [Animation clips](../animation/clips.md)
- Scripting API: [BlendShapes](../../api/abyss.core.blendshapes.md), [BlendShapeKey](../../api/abyss.core.blendshapekey.md), [BlendShapeWeight](../../api/abyss.core.blendshapeweight.md), [World](../../api/abyss.core.world.md) (`BlendShapes`, `BlendShapeNames` and `BlendShapeRanges`)
