# Meshes and materials

An entity is drawn in 3D by a mesh, its shape, and a material, its surface. This page covers the components that hold them, material files, and meshes and materials made from code.

## How they fit together

Meshes and materials are assets. An entity holds a mesh in its **Mesh 3D** component and a material in its **Mesh Material 3D** component. Many entities can share the same mesh and material, so a change to a material changes every entity drawn with it.

A mesh is one of the engine's shapes, a mesh from a [model](models.md), or one your code makes. A material is either Bevy's lit surface, called **Standard**, or one that runs your own [shader](shaders.md). A material can be a file in your assets, part of a model, or made by your code.

## 3D objects

**Entity ▸ 3D Object** (also under the Hierarchy's **+** and right-click menus) makes an entity with one of the engine's shapes:

| Object | Shape |
| --- | --- |
| **Cube** | 1 unit on each side. |
| **Sphere** | 1 unit across. |
| **Capsule** | 1 unit across and 2 high. |
| **Cylinder** | 1 unit across and 2 high. |
| **Plane** | 10 units on each side, flat on X and Z, facing up. |
| **Quad** | 1 unit on each side, flat on X and Y, facing +Z. |

Each object has a white surface of its own, so changing one cube's surface changes only that cube. These shapes exist in every world, including a built game.

## Mesh 3D

The mesh an entity is drawn as.

| Property | Description |
| --- | --- |
| **Mesh** | One of the engine's shapes, or a model's mesh, shown as *model › mesh*. |
| **Cast Shadows** | Whether the mesh casts shadows. On by default. |
| **Receive Shadows** | Whether shadows fall on the mesh. On by default. |

To set the mesh, drop a model from the Project panel onto **Mesh** to use its first mesh, or unfold the model and drop one of its meshes. The button beside the slot lists the engine's shapes under **Built In** and model meshes under **Models**.

A Mesh 3D added with **Add Component** starts empty. Giving an entity a mesh also gives it a Transform, at the origin if it had none.

## Mesh Material 3D

The material an entity is drawn with. Its one property is **Material**. The header says **Standard Material** or **Shader Material**.

To give entities a material file, do one of these:

- Drop it onto the **Material** slot, or pick it with the slot's button.
- Drop it onto an entity's row in the Hierarchy.
- Drop it onto an entity in the Scene panel.

The slot also takes a model's material, unfolded from the model in the Project panel.

Below the components, the Inspector shows the material the entity is drawn with. Editing it there changes the material itself, and every entity that uses it. To change its textures, select the material file in the Project panel.

## Material files

A material file is a `.mat` in your assets. To make one:

1. In the Project panel, choose **Material** from the **+** menu, or **New Material** from the right-click menu.
2. Type a name for the new `NewMaterial.mat`.
3. Select it to edit it in the Inspector.

Edits save to the file as you make them, with no **Apply**. Ctrl+Z undoes each one. They belong to the file, so they last after you stop Play, and saving the scene doesn't save them.

The file is JSON. `shader` is `standard` or a file in your `shaders` folder. `values` holds what you changed and `textures` the images in its slots. `ids` keeps each file's identity, so a moved or renamed image or shader is still found.

```json
{
  "abyssMaterial": 2,
  "ids": {
    "base_color": "6d33cf113bfc4cd183855291b38be3c0"
  },
  "shader": "standard",
  "textures": {
    "base_color": "textures/wall.png"
  },
  "values": {
    "base_color": [0.58, 0.04, 0.03, 1],
    "perceptual_roughness": 0.5
  }
}
```

If another program changes the file, such as a text editor or a checkout, the editor reads it again. If the file is deleted or can't be read, entities drawn with it turn **magenta** and the Inspector shows **Missing**. They draw normally again once the file is back.

A model's materials can be saved as material files with **Extract Materials** in its import settings (see [Models](models.md)).

## The material Inspector

Select a material file to edit it. The **Shader** list picks **Standard** or one of your shaders. Values the new shader doesn't use stay in the file, so switching back restores them.

### Standard

| Property | Description |
| --- | --- |
| **Unlit** | Ignores lights and draws its color as is. |
| **Double Sided** | Draws the back faces of triangles too. |
| **Flip Normal Map Y** | Reads the normal map's green channel upside down, as some tools write it. |
| **Transparency** | How it draws over what's behind it. See [Transparency](#transparency). |
| **Base Color** | Its color, with alpha. Multiplies the base color texture. |
| **Emissive** | Light it gives out, which can be brighter than white. Multiplies the emissive texture. |
| **Metallic** | 0 for a non-metal, 1 for a metal. |
| **Perceptual Roughness** | 0 for a mirror, 1 for chalk. |
| **Reflectance** | How much light a non-metal reflects head on. The default, 0.5, is about 4%. |
| **Alpha Cutoff** | With **Mask**, the alpha below which a pixel isn't drawn. |

Below them are five texture slots. Drop an image on a slot, or pick one with its button. **None** empties it.

| Slot | Description |
| --- | --- |
| **Base Color Texture** | The surface color. |
| **Emissive Texture** | The light it gives out. |
| **Metallic Roughness Texture** | Roughness in green, metalness in blue. |
| **Normal Map Texture** | Normals, for detail the mesh doesn't have. |
| **Occlusion Texture** | How much ambient light reaches each point, in red. |

Import a normal map image with **Texture Type** set to **Normal Map** (see [Textures](textures.md)).

### Shader materials

A material running your shader shows **Double Sided**, **Transparency**, then a row for each value and a slot for each texture the shader takes. See [Shaders](shaders.md).

### Transparency

| Choice | Description |
| --- | --- |
| **Opaque** | Drawn whole, ignoring alpha. The default. |
| **Mask** | Each pixel is drawn or not, by its alpha against **Alpha Cutoff**. For leaves, fences and cut-outs. |
| **Blend** | Blended over what's behind it by its alpha. |
| **Premultiplied** | Blended, with its color already multiplied by its alpha. |
| **AlphaToCoverage** | Alpha sets how many samples of a pixel it covers. Needs the camera's MSAA. |
| **Add** | Added to what's behind it, like light. |
| **Multiply** | Multiplied into what's behind it, like a tint. |

In a material file, it's `"alpha_mode"` in lowercase with underscores, such as `"blend"` or `"alpha_to_coverage"`. Double Sided is `"double_sided": true`.

## Materials from code

Systems reach assets through `context.Assets`. These calls run right away and are safe from parallel systems. To give an asset to an entity, use the commands `context.Commands.SetMesh` and `context.Commands.SetMaterial`. A flow uses `flow.Assets`, and a plugin's `Build` uses `schedule.World`.

### Load and make materials

To load a material file or a model's material by key, tick **Addressable** on it (see [Keys in code](../concepts/assets.md#keys-in-code)):

```csharp
MaterialId red = context.Assets.LoadMaterial(Addresses.Materials.Red);
MaterialId wood = context.Assets.LoadMaterial(Addresses.Models.Door.Materials.Wood);
```

The material loads in the background and draws white until it's ready. `context.Assets.StateOf(red)` returns `Loading`, `Loaded` or `Failed`.

To make a Standard material, start from `MaterialSpec.Default`, which is white and fairly rough, and change what you need. A zeroed `MaterialSpec` is black and fully transparent. Colors are linear.

```csharp
MaterialId gold = context.Assets.CreateMaterial(MaterialSpec.Default with
{
    Red = 1f, Green = 0.77f, Blue = 0.34f,
    Metallic = 1f,
    PerceptualRoughness = 0.3f,
});

MaterialId glass = context.Assets.CreateMaterial(MaterialSpec.Colored(0.6f, 0.8f, 1f, 0.3f) with
{
    Transparency = AlphaKind.Blend,
});
```

A texture slot takes an image id, such as `spec with { BaseColorTexture = image.Value }`, or `spec.WithTexture(image.Value)` for the base color (see [Textures](textures.md)). To make a material that runs your shader, call `CreateMaterial(shaderId)` (see [Shaders](shaders.md)).

### Give an entity a mesh and a material

A system that sets meshes or materials declares `AndSetMesh` or `AndSetMaterial` in its structural access:

```csharp
schedule.Add("Gild", [crown.Read()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        foreach (ulong entity in chunk.Entities)
        {
            context.Commands.SetMaterial(entity, gold);   // keeps its mesh
        }
    }
}, structural: StructuralAccess.None.AndSetMaterial);
```

`SetMesh(entity, mesh, material)` sets both, and has a form for many entities at once. Pass `default` as the material to keep the current one. An id that names no asset is an error when the command applies.

### Change a material

`SpecOf` reads a Standard material and `UpdateMaterial` changes it for every entity that uses it:

```csharp
MaterialSpec now = context.Assets.SpecOf(gold);
context.Assets.UpdateMaterial(gold, now with { EmissiveRed = 2f, EmissiveGreen = 1.4f, EmissiveBlue = 0.5f });
```

Changing a file's material from code doesn't write the file. A scene saved afterward keeps the new values.

`context.Assets.MaterialOf(entity)` returns an entity's material, and `MeshOf(entity)` its mesh and material, or null.

### Give one entity its own surface

To make one entity look different, give it a copy. `CopyMaterial` copies a material, sharing its images:

```csharp
schedule.Add("Tint one", [tint.Read()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        foreach (ulong cube in chunk.Entities)
        {
            MaterialId mine = context.Assets.CopyMaterial(context.Assets.MaterialOf(cube)!.Value);
            context.Assets.UpdateMaterial(mine, context.Assets.SpecOf(mine) with { Red = 1f, Green = 0.2f, Blue = 0.2f });
            context.Commands.SetMaterial(cube, mine);   // its mesh stays as it is
            context.Assets.Release(mine);               // the cube keeps it, and it goes when the cube does
        }
    }
}, structural: StructuralAccess.None.AndSetMaterial);
```

### Release assets

An asset stays while something holds it, such as your code, an entity drawn with it, or a material that uses an image. `context.Assets.Release` drops your hold. The asset is freed once nothing holds it, and its id stops working. The usual pattern is to make a material, give it to entities, and release it right away, as above.

When you stop Play in the editor, everything the game made is released.

## Meshes from code

### Make a mesh

`CreateMesh` takes vertex data from your arrays. `Positions` (x, y, z per vertex) and `Indices` (three per triangle, counterclockwise from the front) are required. `Normals` (x, y, z), `Uvs` (u, v) and colors are optional, but each needs one entry per vertex. Lighting needs normals, and textures need UVs.

```csharp
float[] positions = [0, 0, 0,  1, 0, 0,  1, 1, 0,  0, 1, 0];
float[] normals = [0, 0, 1,  0, 0, 1,  0, 0, 1,  0, 0, 1];
float[] uvs = [0, 1,  1, 1,  1, 0,  0, 0];
uint[] indices = [0, 1, 2,  0, 2, 3];

MeshId square = context.Assets.CreateMesh(new MeshData
{
    Positions = positions,
    Normals = normals,
    Uvs = uvs,
    Indices = indices,
});
context.Commands.SetMesh(entity, square, gold);
context.Assets.Release(square);
```

A count that doesn't match, or an index past the last vertex, is refused right away with a message.

The engine's shapes are available by name: `context.Assets.MeshByName("Cube")`, and `Sphere`, `Capsule`, `Cylinder`, `Plane` and `Quad`.

### Replace a mesh

`UpdateMesh` replaces a mesh's data under the same `MeshId`, for example when a chunk of a block world changes. Entities draw the new data from the next frame, and a Mesh Collider 3D built from it updates at the next physics step.

```csharp
context.Assets.UpdateMesh(chunk, new MeshData { Positions = positions, Normals = normals, Indices = indices });
uint times = context.Assets.MeshRevision(chunk);   // how many times it has been replaced
```

You can call it from any system. Model meshes and the engine's shapes can't be updated, so make your own mesh.

### Vertex colors

A mesh can have a linear color per vertex, which the Standard material multiplies its color by. Pass either `Colors`, four floats per vertex from 0 to 1, or `Colors32`, four bytes per vertex with red first (`0xAABBGGRR`).

```csharp
context.Assets.UpdateMesh(chunk, new MeshData { Positions = positions, Normals = normals, Colors32 = shade, Indices = indices });
```

Your shader reads them as `in.color` when `VERTEX_COLORS` is defined.

## Notes

- A scene saves an entity's mesh and material together. An entity of the scene with only one of them saves neither, so give it both. A prefab instance that removed its mesh or material saves that as an override (see [Overrides](../concepts/scenes-and-prefabs.md#overrides)).
- A material running your shader is saved in the scene only as the material file it came from.
- A material file that names an image the editor can't read draws without it, and the log says so once.
- A build packs materials in a binary form of its own (see [Build and run your game](../getting-started/build.md)).

## See also

- [Models](models.md)
- [Textures](textures.md)
- [Shaders](shaders.md)
- [Lights](lights.md)
- Scripting API: [AssetAccess](../../api/abyss.core.assetaccess.md), [CommandBuffer](../../api/abyss.core.commandbuffer.md), [StructuralAccess](../../api/abyss.core.structuralaccess.md), [MaterialSpec](../../api/abyss.core.materialspec.md), [AlphaKind](../../api/abyss.core.alphakind.md), [MeshData](../../api/abyss.core.meshdata.md), [MeshId](../../api/abyss.core.meshid.md), [MaterialId](../../api/abyss.core.materialid.md), [MaterialAddress](../../api/abyss.core.materialaddress.md), [MeshAddress](../../api/abyss.core.meshaddress.md), [MaterialFiles](../../api/abyss.core.materialfiles.md)
