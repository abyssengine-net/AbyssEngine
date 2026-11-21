# Models

A model is a file from a modeling tool with meshes, materials, a skeleton and animation clips. This page covers importing models and loading their parts from code. To place a model in a scene, see [Models are prefabs](../concepts/scenes-and-prefabs.md#models-are-prefabs).

## Model files

Put model files anywhere in your project's `assets/` folder.

| Format | Extensions | Units and axes |
| --- | --- | --- |
| glTF | `.gltf` with its `.bin` and images beside it, or `.glb` | Meters, +Y up. |
| FBX | `.fbx` | Converted on import. A file in centimeters with +Z up, as Blender and 3ds Max write it, arrives upright and in meters. |
| OBJ | `.obj`, with the `.mtl` its `mtllib` line names, or a `.mtl` of the same name | Read as meters, +Y up. |

Every model imports in meters with +Y up. FBX and OBJ materials become Standard materials, with their color, texture, roughness, transparency, normal map and emission. An OBJ with no `.mtl` imports white.

## Import settings

The editor imports a model's meshes and embedded images into the `cache/` folder, then builds its prefab. Your source file doesn't change. A model is imported again when its file, a file it uses, or its settings change. See [Importing](../concepts/assets.md#importing).

To change how a model imports:

1. Select it in the Project panel.
2. In the Inspector, change settings in the **Model**, **Animation** or **Materials** tab.
3. Click **Apply** to import it again, or **Revert** to undo your changes.

Every instance of the model in the open scene updates when the import finishes. If the import fails, the Inspector and the **Logs** panel say why.

### Scene

| Property | Description |
| --- | --- |
| **Scale Factor** | How much larger than the file the model is. Must be greater than 0. |
| **Bake Axis Conversion** | Turns the model half a turn about Y, from glTF's front (+Z) to the engine's forward (−Z). |
| **Preserve Hierarchy** | Gives the prefab its own root named after the file, even when the file has a single top node. |
| **Cast Shadows** | Whether the model's meshes cast shadows. On by default. |
| **Receive Shadows** | Whether shadows fall on the model's meshes. On by default. |
| **Import Cameras** | Imports the file's cameras. On by default. See [Cameras](#cameras). |

With **Cast Shadows** or **Receive Shadows** off, an instance can still turn it back on in its Mesh 3D.

### Cameras

A glTF or FBX camera imports as a 3D Camera on its node, with the file's projection, field of view and clipping planes, scaled with the model. If the file's clips move the camera's node, they move the camera. An animated field of view isn't played.

An imported camera starts with **Is Active** off, so it doesn't replace your scene camera. Turn it on in the Inspector, or from a script when its cutscene plays.

With **Import Cameras** off, a camera node imports as an empty entity.

### Geometry

| Property | Description |
| --- | --- |
| **Index Format** | **Auto** uses 16-bit indices for meshes up to 65,535 vertices and 32-bit above. **16 bits** uses 16-bit wherever it can. **32 bits** always uses 32-bit. |
| **Normals** | **Import** uses the file's and calculates missing ones. **Calculate** always calculates them. **None** is for unlit meshes. |
| **Smoothing Angle** | 0 to 180 degrees, 60 by default. Faces that meet at a smaller angle are smoothed together. Needs Normals at **Calculate**. |
| **Tangents** | **Import** uses the file's and calculates missing ones. **Calculate Mikktspace** always calculates them. **None** saves 16 bytes a vertex, for meshes with no normal map. |
| **Import Blend Shapes** | Imports blend shapes (glTF morph targets). On by default. See [Blend shapes](blend-shapes.md). |
| **Blend Shape Normals** | **Import**, **Calculate** or **None**. See [Blend shapes](blend-shapes.md). |

A normal map needs tangents. A mesh with no texture coordinates can't have tangents, and the log says so.

### Baking

A package can compute data from each mesh at import, and adds a tick for it in a **Baking** section. With the Physics 3D package, **Physics 3D** bakes the shape a Mesh Collider 3D uses (see [3D physics bodies](../physics-3d/bodies.md)). The section is hidden when no package bakes anything.

### Animation

| Property | Description |
| --- | --- |
| **Import Animation** | Imports the model's clips. Off, the skin is still imported, so clips from another file can move it. |
| **Rig** | **No skin**, or how many skins and joints the model has. |
| **Skeleton** | The model these clips are for, when the clips are in a separate file. See [Clips for another model](#clips-for-another-model). |
| **Root Motion Bone** | The bone whose movement drives root motion. The top bone by default. See [Root motion](../animation/clips.md#root-motion). |

Below them is a row for each clip with its **Length** and a **Loop** tick, which starts off. Select a clip to see its timeline and **Root Motion** settings. For events, curves and sync markers, see [Animation clips](../animation/clips.md).

### Materials

The tab has a slot for each of the model's materials, by its name in the file, or a label such as `Material0`. A slot starts as **The model's own**. To replace one, drop a material file on the slot, or pick one with its button, then click **Apply**. Every instance updates without importing the meshes again.

**Extract Materials** saves each material as a `.mat` file in a `Materials` folder beside the model, with each embedded image beside them, such as `crate_Texture0.png`. Each slot then uses its file, so you edit them like any material (see [Meshes and materials](meshes-and-materials.md)). Existing files aren't overwritten. A taken name gets a number.

If a model names an image path your project doesn't have, such as `..\Textures\skin.png`, the editor uses the nearest image of that name. It looks in parent folders first, then subfolders. A missing image is named in the log, and the model draws without it until you add it.

An image file the model uses imports with its own settings. Set a normal map's **Texture Type** to **Normal Map** yourself (see [Textures](textures.md)).

### Meshes

The end of the **Model** tab lists each imported mesh with its label (such as `Mesh0/Primitive0`), vertices, triangles, blend shapes, vertex data, index size, memory and size in meters. A mesh with several materials is split into one mesh per material.

### Preview

The bottom of the Inspector shows the model. Drag to turn around it and use the wheel to zoom. With a clip selected, it plays the clip.

## A model's parts in the Project panel

Click the arrow on a model's tile to show its meshes, materials, clips and skeleton. Select a part to see it in the Inspector.

Drag a part onto a slot that takes it:

- A mesh onto the **Mesh** slot of a **Mesh 3D**.
- A material onto the **Material** slot of a **Mesh Material 3D**.
- A clip onto an animator state's **Clip** slot. A model with one clip can be dropped there itself.

A part isn't a file. You can't rename, move or copy it.

## Clips for another model

Animations are often exported in files of their own, such as `Dino_Idle.fbx` beside `Dino.fbx`. A clip moves bones by name, so it plays on any model with those bones. When paths differ, it matches by full path, then by the end of the path, then by bone name. The animator logs once which bones its skeleton lacks.

To link the clips to their model, drop the model on the **Skeleton** slot in the clip file's **Animation** tab, or pick it from the list. Then:

- The preview plays the clips on that model.
- A clip's row lists its **Bones** beside the model's bones, with **None of its name** in amber for a bone it can't find.
- An animator state's Clip list groups the clips under that model.

The Skeleton is for the editor only. Applying it doesn't import anything again, and the game plays the clips the same way without it.

## Several models at once

Select several models in the Project panel to edit them together, in any mix of formats. A setting that differs between them shows a dash. A change applies to every model. **Apply** imports each model you changed, and **Revert** undoes them all.

Together you can change the Scene, Geometry and Baking settings, **Import Animation**, **Skeleton**, **Loop** for every clip, and **Extract Materials**. The preview, meshes, clip rows and material slots show for one model at a time.

To give a model's clip files their Skeleton in one step, select the model and all its clip files, then pick the model in the Skeleton slot. The model keeps its own skeleton.

## Models in code

A model's key is a `PrefabAddress`. It holds the keys of its clips, and its meshes under `Meshes`, materials under `Materials` and blend shapes under `BlendShapes` (see [Blend shapes in code](blend-shapes.md#blend-shapes-in-code)). The model must be addressable (see [Keys in code](../concepts/assets.md#keys-in-code)).

```csharp
PrefabId door = context.Assets.LoadPrefab(Addresses.Models.Door);                    // the whole model, as a prefab
ClipId open = context.Assets.LoadClip(Addresses.Models.Door.Open);                    // one of its clips
MeshId frame = context.Assets.LoadMesh(Addresses.Models.Door.Meshes.Frame);           // one of its meshes
MaterialId wood = context.Assets.LoadMaterial(Addresses.Models.Door.Materials.Wood);  // one of its materials

ulong made = context.Commands.Instantiate(door, position, rotation);
```

Each mesh key is named after its mesh. A mesh with several materials has a key for each part, named after both, such as `BodySkin`. A material key loads the file in the model's Materials slot, or the model's own material. For an addressable model, the Inspector shows each key, ready to copy. For `Instantiate`, see [Instance prefabs from code](../concepts/scenes-and-prefabs.md#instance-prefabs-from-code).

A build packs each model the game uses as imported, so a built game reads no model files. A game run with `dotnet run` uses the editor's imports from the cache, and doesn't draw a model the editor never imported.

## Notes

- Lights aren't imported. A light node becomes an empty entity, so add the light in the scene.
- Each vertex uses its four strongest bones.
- Texture transforms and a second set of texture coordinates aren't read. FBX roughness and metalness textures and opacity maps aren't supported.
- A node mirrored by a negative scale draws inside out.
- An OBJ file has no units, so set its **Scale Factor** if it wasn't made in meters.

## See also

- [Meshes and materials](meshes-and-materials.md)
- [Blend shapes](blend-shapes.md)
- [Animation clips](../animation/clips.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md#models-are-prefabs)
- Scripting API: [PrefabAddress](../../api/abyss.core.prefabaddress.md), [MeshAddress](../../api/abyss.core.meshaddress.md), [MaterialAddress](../../api/abyss.core.materialaddress.md), [ClipAddress](../../api/abyss.core.clipaddress.md), [AssetAccess](../../api/abyss.core.assetaccess.md), [ImportSettings](../../api/abyss.core.importsettings.md), [ImportIndexFormat](../../api/abyss.core.importindexformat.md), [ImportNormals](../../api/abyss.core.importnormals.md), [ImportTangents](../../api/abyss.core.importtangents.md), [ClipSettings](../../api/abyss.core.clipsettings.md)
