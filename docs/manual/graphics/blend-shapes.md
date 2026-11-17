# Blend shapes

A blend shape is another shape of a model's mesh, made in a modeling tool: a smile, a blink, a muscle flexed. The mesh can be drawn as any mix of its blend shapes, each by its **weight**, from 0, none of it, to 1, all of it. glTF calls them morph targets, and Blender calls them shape keys. This page covers importing them, setting their weights in the Inspector and from code, and clips that play them.

## Importing blend shapes

A model's blend shapes are imported with its meshes from glTF and FBX files. An OBJ has none. Each shape keeps its name from the file:

- A glTF shape is named as the mesh's `targetNames` name it, which Blender writes. Where the mesh names none, it takes the name its exporter gave the shape's data. Where there is no name at all, it is `Shape0`, `Shape1` and so on.
- An FBX shape is named after its blend shape channel.

A shape starts at the weight the file gives it. Bevy draws a mesh with up to 256 shapes; a shape with in-betweens takes one of those for each of its frames (see below). The import keeps the first shapes that fit and the log says how many it left out.

**Import Blend Shapes**, in the Geometry section of a model's import settings, is on unless you turn it off. Turn it off for a model whose shapes the game never uses: its meshes are imported without them, which saves the memory they take, and clips' channels that move them are left out too. The model's Inspector shows how many blend shapes each mesh has, beside its vertices and triangles.

When the Scale Factor or Bake Axis Conversion changes a model's size or turn, its blend shapes are scaled and turned with it.

### Blend shape normals

A shape that bends a surface also turns its normals, so it is lit as it is bent. **Blend Shape Normals**, under Import Blend Shapes, says where those turns come from:

| Choice | What it does |
| --- | --- |
| **Import** | The file's, for every shape the file gives them for. A shape the file gives none for, as some exporters write one, has them calculated. Where **Normals** is **Calculate**, the mesh's normals are not the file's, so every shape's are calculated. |
| **Calculate** | Calculated for every shape, whatever the file has. |
| **None** | No turns: a shape moves the vertices and is lit as the mesh is. |

A shape's normals are calculated as the mesh's are, with the same **Smoothing Angle**: each face is smoothed with the same neighbors as on the mesh itself, so an edge that is smooth on the mesh stays smooth as the shape bends it, and a sharp edge stays sharp. What the shape changes is added to the mesh's own normals, the file's or calculated.

Its tangents are the file's where the file's tangents are kept, and otherwise the shape leaves them as the mesh has them.

### In-betweens

An FBX blend shape channel can hold more than one shape: its full shape at a weight of 1, and **in-betweens**, shapes it passes through on the way. An in-between can be at 0.5, so a brow arches before it lifts, or at -1, so one channel takes a mouth from sad at -1 to happy at 1. Maya and 3ds Max write them this way.

Such a channel is imported as one blend shape, with one weight. Between two of its frames, the mesh goes straight from one frame's shape to the next. Past its last frame on either side, it goes on the way it was going, as ufbx reads the file. A weight of -0.5 on a sad-to-happy mouth is half of the sad shape, not the happy shape turned inside out. Its clips play the weight across its frames as the file does.

A shape with a frame below 0 slides from -1 to 1 in the Inspector. Every other shape slides from 0 to 1.

## Blend Shapes in the Inspector

An entity of a model's prefab whose mesh has blend shapes carries a **Blend Shapes** component, with a weight for each shape, named after it. Drag a weight's slider, or type a number in the box beside it, to see the mesh change in the Scene view.

A mesh with more than eight shapes, such as a face, has a search box above its weights. Type part of a name to see only the shapes that have it.

The weights are saved with the scene. In an instance of a model, a weight you change is an override of the model's prefab, marked in the Inspector as any other, which **Revert** takes back.

## Blend shapes in code

The build writes a key for each blend shape of an addressable model, under its model's key, as it writes keys for the model's clips and meshes (see [Models in code](models.md#models-in-code)). Set a shape's weight by its key, through `world.BlendShapes(entity)`:

```csharp
BlendShapes face = world.BlendShapes(character);
face[Addresses.Models.Hero.BlendShapes.Smile] = 0.75f;
face[Addresses.Models.Hero.BlendShapes.Blink] = blinking ? 1f : 0f;
float smiling = face[Addresses.Models.Hero.BlendShapes.Smile];
```

`entity` can be the model's root, or any entity of it. A weight is set on every mesh at or under that entity that has the shape, so a character whose head and teeth are separate meshes, each with a `Smile`, smiles with both.

A key is checked when the game is built. When a shape is renamed or removed from the model, every place the game uses its key fails to build, instead of setting a weight that does nothing.

Weights past 0 and 1 work: 1.5 pushes a shape further than it was made, and a negative weight pushes the other way. The Inspector's slider stays between 0 and 1, or between -1 and 1 for a shape with in-betweens below 0. `world.BlendShapeRanges(entity)` says where each shape's frames reach.

### By name

A model the game downloads has no keys, so set its shapes by their names instead: `face["Smile"] = 1f`. A name written in quotes, where a model in the project has a shape by that name, is a build error (ABYSS043) that names the key to use. Ask first with `Has("Smile")`, or use `TrySet`, which sets a shape only where a mesh has it and says whether one did.

Setting or reading a shape that no mesh at or under the entity has throws an `ArgumentException`.

## Clips that play blend shapes

A clip a model brings with it can move its blend shapes' weights, as a glTF clip's weights channel or an FBX blend shape channel's Deform Percent does. Such a clip plays them as it plays the model's bones, and the Blend Shapes component shows the weights it plays.

While a clip plays a mesh's weights, the clip wins for every shape of that mesh: what a script sets is drawn over by the clip, as a bone's transform is. When the clip stops, the weights stay where it left them until something sets them.

## Keying blend shapes

A clip file, or a model's own clip in its import settings, can key a blend shape's weight on a curve, as it keys any other value (see [Curves](../animation/clips.md#curves)). **Curve** lists, under the components' fields, every blend shape of the meshes under the Animator, each after the node drawing it: **Head · Smile**. Pick one, and the curve goes on the clip with a key at the playhead, on that node; the dopesheet shows it under the node, by the shape's name.

As the clip plays, the shape's weight is the curve's value, drawn that same frame, on every mesh at or under that node with a shape of that name. A curve on a shape the model's own clip also plays wins over the clip's channel, as it is written after it.

While the Animation window follows an Animator and has one of its clip files picked, the meshes under the Animator show the weights the clip has at the playhead, so you see the face you key as you move the playhead. Only what is drawn shows them: the Blend Shapes component, and the scene you save, keep the weights you set, and the window puts them back when it lets go.

## In the Scripting API

- [BlendShapes](../../api/abyss.core.blendshapes.md): a model's blend shapes at and under an entity, from `world.BlendShapes(entity)`.
- [BlendShapeKey](../../api/abyss.core.blendshapekey.md): the key the build writes of each shape.
- [BlendShapeWeight](../../api/abyss.core.blendshapeweight.md): one weight of the Blend Shapes list, for reading the list as it is.
- [World](../../api/abyss.core.world.md): `BlendShapes`, `BlendShapeNames` and `BlendShapeRanges`.
