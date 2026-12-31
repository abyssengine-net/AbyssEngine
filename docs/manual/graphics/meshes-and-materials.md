# Meshes and materials

An entity is drawn in 3D by a mesh, its shape, and a material, its surface. Both are assets that many entities can share, so a change to a material changes every entity drawn with it. A mesh is one of the engine's shapes, a mesh from a [model](models.md), or one your code makes. A material is either Bevy's lit surface, called **Standard**, or one that runs your own [shader](shaders.md).

## 3D objects

**Entity ▸ 3D Object** makes a **Cube**, **Sphere**, **Capsule**, **Cylinder**, **Plane** or **Quad**. Each is 1 unit across. The **Capsule** and **Cylinder** are 2 high, the **Plane** is 10 units on each side and faces up, and the **Quad** faces +Z. Each object has a white surface of its own, so changing one cube's surface changes only that cube.

## Mesh 3D

The mesh an entity is drawn as.

| Property | Description |
| --- | --- |
| **Mesh** | One of the engine's shapes, or a model's mesh, shown as *model › mesh*. |
| **Cast Shadows** | Whether the mesh casts shadows. On by default. |
| **Receive Shadows** | Whether shadows fall on the mesh. On by default. |

To set the mesh, drop a model from the Project panel onto **Mesh** to use its first mesh, or unfold the model and drop one of its meshes.

A mesh flipped by a negative scale, on its own Transform or a parent's, still shows its outside, as a mirror would.

## Mesh Material 3D

The material an entity is drawn with, in its **Material** slot. To give an entity a material file, drop the file onto the slot, onto the entity's row in the Hierarchy, or onto the entity in the Scene panel.

Below the components, the Inspector shows the material. Editing it there changes the material itself, and every entity that uses it.

## Material files

A material file is a `.mat` in your assets. To make one:

1. In the Project panel, choose **Material** from the **+** menu.
2. Type a name.
3. Select it to edit it in the Inspector.

Edits save to the file as you make them. They last after you stop Play, and saving the scene doesn't save them. If the file is deleted or can't be read, entities drawn with it turn **magenta**.

To save a model's materials as material files, use **Extract Materials** in its import settings (see [Models](models.md)).

## The material Inspector

The **Shader** list picks **Standard** or one of your shaders.

The preview at the foot of the Inspector shows the material as you edit it. The buttons on the preview's row pick the shape: a sphere, cube, cylinder, capsule or plane. The editor remembers your choice for every material. Drag across the preview to turn it, and use the wheel to move closer. The lit bulb button switches the preview's light off and on. With the light off, you see only the soft studio around the shape, which shows what a metal reflects and what glows by itself. The curved arrow button puts the view back where it started. Click the arrow at the start of the row to fold it away and give the material's settings more room. A material running a sprite's shader is shown on a white square sprite instead, one running a UI shader on a square UI element, and one running a text shader on the letters Aa. None of them has shape or light buttons, and its picture in the Project panel shows the same.

### Standard

| Property | Description |
| --- | --- |
| **Unlit** | Ignores lights and draws its color as is. |
| **Double Sided** | Draws the back faces of triangles too. |
| **Flip Normal Map Y** | Reads the normal map's green channel upside down. |
| **Vertex Colors** | Multiplies its color by the mesh's vertex colors. See [Vertex colors](#vertex-colors). |
| **Alpha Mode** | How it draws over what's behind it. See [Alpha mode](#alpha-mode). |
| **Base Color** | Its color, with alpha. Multiplies the base color texture. |
| **Emissive** | Light it gives out. Multiplies the emissive texture. |
| **Metallic** | 0 for a non-metal, 1 for a metal. |
| **Perceptual Roughness** | 0 for a mirror, 1 for chalk. |
| **Reflectance** | How much light a non-metal reflects head on. |
| **Alpha Cutoff** | With **Mask**, the alpha below which a pixel isn't drawn. |

The texture slots are **Base Color Texture**, **Emissive Texture**, **Metallic Roughness Texture** (roughness in green, metalness in blue), **Normal Map Texture** and **Occlusion Texture** (in red). Import a normal map with **Texture Type** set to **Normal Map**, and turn **sRGB (Color Texture)** off for a metallic-roughness or occlusion texture (see [Textures](textures.md)). To combine separate metallic and roughness maps into one, make a [packed texture](textures.md#packed-textures).

**Tiling** and **Offset**, under the slots, apply to all five textures. **Tiling** is how many times each repeats across the mesh along U and V, 1 and 1 by default. **Offset** moves them along U and V, in whole textures. A texture repeats only where its **Wrap Mode** is **Repeat**, the default for every type but Sprite. In code they are `TilingX`, `TilingY`, `OffsetX` and `OffsetY`. A material running your shader has them only if the shader declares them (see [Tiling and Offset](shaders.md#tiling-and-offset)).

**UV1 Textures**, under them, ticks the textures laid by the mesh's second UV set instead of its first, such as an occlusion texture baked to a second set. On a mesh with no second set, they use the first. A model's material takes it from its file. In code it is `Uv1Textures`, a `StandardTextures` value such as `StandardTextures.Occlusion`.

A material running your shader shows **Double Sided**, **Alpha Mode**, then a row for each value and a slot for each texture the shader takes. See [Shaders](shaders.md).

### Alpha mode

| Choice | Description |
| --- | --- |
| **Opaque** | Drawn whole, ignoring alpha. The default. |
| **Mask** | Each pixel is drawn or not, by its alpha against **Alpha Cutoff**. For leaves and fences. |
| **Blend** | Blended over what's behind it by its alpha. |
| **Premultiplied** | Blended, with its color already multiplied by its alpha. |
| **AlphaToCoverage** | Alpha sets how many samples of a pixel it covers. Needs MSAA. |
| **Add** | Added to what's behind it, like light. |
| **Multiply** | Multiplied into what's behind it, like a tint. |

In code it is `AlphaMode`, such as `AlphaMode.Blend`.

## Materials from code

Systems reach assets through `context.Assets`, a flow through `flow.Assets`. To give an asset to an entity, use the commands `context.Commands.SetMesh` and `context.Commands.SetMaterial`.

### Load and make materials

To load a material file by key, tick **Addressable** on it (see [Keys in code](../concepts/assets.md#keys-in-code)). It draws white until it has loaded.

```csharp
MaterialId red = context.Assets.LoadMaterial(Addresses.Materials.Red);
```

To make a Standard material, start from `MaterialSpec.Default`, which is white and fairly rough, and change what you need.

```csharp
MaterialId gold = context.Assets.CreateMaterial(MaterialSpec.Default with
{
    BaseColor = new Color(1f, 0.89f, 0.62f),
    Metallic = 1f,
    PerceptualRoughness = 0.3f,
});
```

A texture slot takes an image id, such as `spec with { BaseColorTexture = image.Value }` (see [Textures](textures.md)).

### Give an entity a mesh and a material

A system that sets meshes or materials declares `AndSetMesh` or `AndSetMaterial` in its structural access:

```csharp
schedule.Add("Gild", [crown.Read()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        foreach (ulong entity in chunk.Entities) context.Commands.SetMaterial(entity, gold);   // keeps its mesh
    }
}, structural: StructuralAccess.None.AndSetMaterial);
```

`SetMesh(entity, mesh, material)` sets both. Pass `default` as the material to keep the current one.

### Change a material

`SpecOf` reads a Standard material and `UpdateMaterial` changes it for every entity that uses it. Changing a file's material from code doesn't write the file. To make one entity look different, give it a copy. `CopyMaterial` copies a material, sharing its images:

```csharp
MaterialId mine = context.Assets.CopyMaterial(context.Assets.MaterialOf(cube)!.Value);
context.Assets.UpdateMaterial(mine, context.Assets.SpecOf(mine) with { BaseColor = new Color(1f, 0.2f, 0.2f) });
context.Commands.SetMaterial(cube, mine);
context.Assets.Release(mine);   // the cube keeps it, and it goes when the cube does
```

### Release assets

An asset stays while your code or an entity holds it. `context.Assets.Release` drops your hold, so release a material once you've given it to entities, as above.

## Meshes from code

### Make a mesh

`CreateMesh` takes vertex data from your arrays. `Positions` (x, y, z per vertex) and `Indices` (three per triangle, counterclockwise from the front) are required. `Normals`, `Uvs` and colors are optional, with one entry per vertex. Lighting needs normals, and textures need UVs.

```csharp
float[] positions = [0, 0, 0,  1, 0, 0,  1, 1, 0,  0, 1, 0];
float[] normals = [0, 0, 1,  0, 0, 1,  0, 0, 1,  0, 0, 1];
uint[] indices = [0, 1, 2,  0, 2, 3];

MeshId square = context.Assets.CreateMesh(new MeshData { Positions = positions, Normals = normals, Indices = indices });
context.Commands.SetMesh(entity, square, gold);
context.Assets.Release(square);
```

The engine's shapes are available by name, such as `context.Assets.MeshByName("Cube")`.

### Replace a mesh

`UpdateMesh` replaces the data of a mesh you made, under the same `MeshId`, for example when a chunk of a block world changes. Entities draw the new data from the next frame.

```csharp
context.Assets.UpdateMesh(chunk, new MeshData { Positions = positions, Normals = normals, Indices = indices });
```

### Vertex colors

A mesh can have a linear color per vertex. Pass `Colors`, four floats per vertex, or `Colors32`, four bytes per vertex with red first. The GPU gets them as given, so `Colors32` takes a quarter of the memory; a model's colors stored as bytes stay bytes too. A shader reads either as four floats. A Standard material multiplies its color by them only with **Vertex Colors** on, `MaterialSpec.VertexColors` in code. A model's material has it on where the model's meshes have colors. A shader reads them as `in.color` when `VERTEX_COLORS` is defined.

## Notes

- A scene saves an entity's mesh and material together. An entity of the scene with only one of them saves neither, so give it both.

## See also

- [Models](models.md)
- [Textures](textures.md)
- [Shaders](shaders.md)
- [Lights](lights.md)
- Scripting API: [AssetAccess](../../api/abyss.core.assetaccess.md), [CommandBuffer](../../api/abyss.core.commandbuffer.md), [StructuralAccess](../../api/abyss.core.structuralaccess.md), [MaterialSpec](../../api/abyss.core.materialspec.md), [AlphaMode](../../api/abyss.core.alphamode.md), [MeshData](../../api/abyss.core.meshdata.md), [MeshId](../../api/abyss.core.meshid.md), [MaterialId](../../api/abyss.core.materialid.md), [MaterialAddress](../../api/abyss.core.materialaddress.md), [MeshAddress](../../api/abyss.core.meshaddress.md), [MaterialFiles](../../api/abyss.core.materialfiles.md)
