# Models

A model is a file from a modeling tool with meshes, materials, a skeleton and animation clips. To place a model in a scene, see [Models are prefabs](../concepts/scenes-and-prefabs.md#models-are-prefabs).

## Model files

Put model files anywhere in your project's `assets/` folder. Every model imports in meters with +Y up.

| Format | Extensions |
| --- | --- |
| glTF | `.gltf` with its `.bin` and images beside it, or `.glb`. |
| FBX | `.fbx`. A file in centimeters with +Z up, as Blender and 3ds Max write it, arrives upright and in meters. |
| OBJ | `.obj`, with its `.mtl`. An OBJ has no units, so set its **Scale Factor** if it wasn't made in meters. |

FBX and OBJ materials become Standard materials. In any model, a material drawing a mesh with vertex colors has **Vertex Colors** on.

Where a file moves or repeats a texture (glTF's `KHR_texture_transform`, or an FBX texture's UV scale and translation), the material's **Tiling** and **Offset** come from it (see [Meshes and materials](meshes-and-materials.md#standard)). A material has one Tiling and Offset for all its textures, so the base color texture's is used. A texture turned in UV space is drawn unturned, and the **Logs** panel says so. A glTF texture that uses the mesh's second set of texture coordinates is drawn by it, ticked in the material's **UV1 Textures**. One that uses a third set or later is drawn by the first, and the **Logs** panel says so.

## Import settings

To change how a model imports:

1. Select it in the Project panel.
2. In the Inspector, change settings in the **Model**, **Animation** or **Materials** tab.
3. Click **Apply**.

Every instance of the model in the open scene updates. If the import fails, the **Logs** panel says why. See [Importing](../concepts/assets.md#importing).

The preview at the foot of the Inspector shows the model in a soft studio. Drag across it to turn it, and use the wheel to move closer. The bulb button switches its light off and on, the curved arrow button puts the view back where it started, and the arrow at the start of its row folds it away. When a new **Scale Factor** is applied, the view starts over, so the model fits again.

### Scene

| Property | Description |
| --- | --- |
| **Scale Factor** | How much larger than the file the model is. |
| **Bake Axis Conversion** | Turns the model half a turn about Y, from glTF's front (+Z) to the engine's forward (−Z). |
| **Preserve Hierarchy** | Gives the prefab its own root named after the file, even when the file has a single top node. |
| **Cast Shadows**, **Receive Shadows** | Whether the model's meshes cast and receive shadows. An instance can turn them back on in its Mesh 3D. |
| **Import Cameras** | Imports the file's cameras. See [Cameras](#cameras). |

### Cameras

A glTF or FBX camera imports as a 3D Camera on its node, and the file's clips move it. It starts with **Is Active** off, so it doesn't replace your scene camera. Turn it on when its cutscene plays.

### Geometry

| Property | Description |
| --- | --- |
| **Index Format** | **Auto** uses 16-bit indices up to 65,535 vertices and 32-bit above. |
| **Normals** | **Import** uses the file's and calculates missing ones. **Calculate** always calculates them. **None** is for unlit meshes. |
| **Smoothing Angle** | With Normals at **Calculate**, faces that meet at a smaller angle are smoothed together. |
| **Tangents** | **Import**, **Calculate Mikktspace**, or **None** for meshes with no normal map. A normal map needs tangents. |
| **Import Blend Shapes** | Imports blend shapes. See [Blend shapes](blend-shapes.md). |
| **Blend Shape Normals** | **Import**, **Calculate** or **None**. See [Blend shapes](blend-shapes.md). |

### Baking

A package can add a tick to a **Baking** section to compute data from each mesh at import. With the Physics 3D package, **Physics 3D** bakes the shape a Mesh Collider 3D uses (see [3D physics bodies](../physics-3d/bodies.md)).

### Animation

| Property | Description |
| --- | --- |
| **Import Animation** | Imports the model's clips. Off, the skin is still imported, so clips from another file can move it. |
| **Rig** | **No skin**, or how many skins and joints the model has. |
| **Skeleton** | The model these clips are for. See [Clips for another model](#clips-for-another-model). |
| **Root Motion Bone** | The bone whose movement drives root motion. See [Root motion](../animation/clips.md#root-motion). |

Below them is a row for each clip with a **Loop** tick, which starts off. See [Animation clips](../animation/clips.md).

### Materials

The tab has a slot for each of the model's materials. To replace one, drop a material file on the slot, then click **Apply**.

**Extract Materials** saves each material as a `.mat` file in a `materials` folder beside the model, and each slot then uses its file (see [Meshes and materials](meshes-and-materials.md)).

If a model names an image path your project doesn't have, the editor uses the nearest image of that name. Set a normal map's **Texture Type** to **Normal Map** yourself (see [Textures](textures.md)).

Some FBX and OBJ materials link a roughness image and a metalness image of their own, as an OBJ's `map_Pr` and `map_Pm` do. The import packs them into one image the model carries, roughness in green and metalness in blue, and the material's **Metallic Roughness Texture** uses it (see [Packed textures](textures.md#packed-textures)). A glossiness or shininess image is turned over into roughness. The Materials tab says which images each was packed from, and when one of them changes, the model is imported again.

## A model's parts in the Project panel

Click the arrow on a model's tile to show its meshes, materials, clips and skeleton. Drag a mesh onto the **Mesh** slot of a **Mesh 3D**, a material onto the **Material** slot of a **Mesh Material 3D**, or a clip onto an animator state's **Clip** slot.

A scene names a part after the model's path, such as `models/door.gltf#Meshes/Frame`. Each part is named by the names in the model file, so adding, removing or reordering parts in your modeling program leaves the others' names as they were:

- A mesh is `Meshes/Frame`. A mesh drawn with several materials is split into a mesh for each, named by its material: `Meshes/Body/Skin`.
- A material is `Materials/Stone`.
- A texture is `Textures/Bark`, by its name in the file, or its image file's name when it has none.
- A part with no name in the file is named by its place: `Meshes/Mesh2`, `Materials/Material0`.
- Parts with the same name are numbered in the file's order: `Meshes/Wheel`, then `Meshes/Wheel2`.

A part renamed in your modeling program gets the new name. A build stops when a scene, prefab or material still uses the old one, and lists each place to fix.

## Clips for another model

A clip moves bones by name, so a clip in a file of its own, such as `Dino_Idle.fbx`, plays on any model with those bones. To link the clips to their model:

1. Select the clip file in the Project panel.
2. In its **Animation** tab, drop the model on the **Skeleton** slot.

The preview then plays the clips on that model. The Skeleton is for the editor only, and the game plays the clips the same way without it.

## Several models at once

Select several models in the Project panel to edit them together. To give a model's clip files their Skeleton in one step, select the model and all its clip files, then pick the model in the Skeleton slot.

## Models in code

A model's key is a `PrefabAddress`. It holds the keys of its clips, and its meshes under `Meshes`, materials under `Materials` and blend shapes under `BlendShapes`. The model must be addressable (see [Keys in code](../concepts/assets.md#keys-in-code)).

```csharp
PrefabId door = context.Assets.LoadPrefab(Addresses.Models.Door);
ClipId open = context.Assets.LoadClip(Addresses.Models.Door.Open);
MeshId frame = context.Assets.LoadMesh(Addresses.Models.Door.Meshes.Frame);
MaterialId wood = context.Assets.LoadMaterial(Addresses.Models.Door.Materials.Wood);

ulong made = context.Commands.Instantiate(door, position, rotation);
```

A mesh with several materials is split into one mesh per material, with a key for each, such as `BodySkin`. The Inspector shows each key of an addressable model. For `Instantiate`, see [Instance prefabs from code](../concepts/scenes-and-prefabs.md#instance-prefabs-from-code).

A game run with `dotnet run` uses the editor's imports from the cache, and doesn't draw a model the editor never imported.

## Notes

- Lights aren't imported. A light node becomes an empty entity, so add the light in the scene.
- An FBX file's textures use the mesh's first set of texture coordinates.

## See also

- [Meshes and materials](meshes-and-materials.md)
- [Blend shapes](blend-shapes.md)
- [Animation clips](../animation/clips.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md#models-are-prefabs)
- Scripting API: [PrefabAddress](../../api/abyss.core.prefabaddress.md), [MeshAddress](../../api/abyss.core.meshaddress.md), [MaterialAddress](../../api/abyss.core.materialaddress.md), [ClipAddress](../../api/abyss.core.clipaddress.md), [AssetAccess](../../api/abyss.core.assetaccess.md), [ImportSettings](../../api/abyss.core.importsettings.md), [ClipSettings](../../api/abyss.core.clipsettings.md)
