# AssetAccess

Struct in `Abyss.Core`, from `Abyss.Core`.

What a running system can do with the world's assets: load, create, copy, change and release them, through [`SystemContext.Assets`](abyss.core.systemcontext.md#assets). A file is loaded by its key, which the build writes for each addressable asset and shader (`Addresses.Pyramid`), or by its identity.

```csharp
public readonly struct AssetAccess
```

## Remarks

It is only the asset half of a world. A system body never gets the world, since spawning mid-frame would move the tables its chunks point into; an asset is in no table, so this is safe while systems run, each call taking the world's asset lock. Giving an asset to an entity changes the entity, so it is a command: [`CommandBuffer.SetMesh`](abyss.core.commandbuffer.md#setmesh) or [`CommandBuffer.SetMaterial`](abyss.core.commandbuffer.md#setmaterial).

## Methods

### LoadImage

```csharp
public ImageId LoadImage(ImageAddress image)
```

Starts loading an image by its key - `Addresses.Icons.Coin` - found by its identity wherever it is, then by its address.

**Parameters**

- `image`: The key the build wrote for an addressable image.

### LoadCubemap

```csharp
public ImageId LoadCubemap(ImageAddress image)
```

Starts loading the cubemap an image is imported as, by its key - `Addresses.Skies.Day` - and returns the id it will be known by, for a camera's [`CameraSkybox`](abyss.core.cameraskybox.md): its own, apart from the flat image the same file is, which a material draws.

**Parameters**

- `image`: The key the build wrote for an addressable image.

### LoadVolume

```csharp
public ImageId LoadVolume(ImageAddress image)
```

Starts loading the 3D texture an image is imported as, by its key - `Addresses.Volumes.Smoke` - and returns the id it will be known by, for a [`FogVolume`](abyss.core.fogvolume.md)'s density: its own, apart from the flat image the same file is.

**Parameters**

- `image`: The key the build wrote for an addressable image.

### LoadMesh

```csharp
public MeshId LoadMesh(MeshAddress mesh)
```

Starts loading a part of a model's mesh by its key - `Addresses.Models.Door.Meshes.Frame` - its model found by its identity wherever it is, then by its address.

**Parameters**

- `mesh`: The key the build wrote for a mesh of an addressable model.

### LoadMaterial

```csharp
public MaterialId LoadMaterial(MaterialAddress material)
```

Starts loading a material by its key - `Addresses.Materials.Test` - found by its identity wherever it is, then by its address.

**Parameters**

- `material`: The key the build wrote for an addressable material.

### StateOf

```csharp
public AssetState StateOf(ImageId image)
```

How far along an image's load is.

**Parameters**

- `image`

### StateOf

```csharp
public AssetState StateOf(MeshId mesh)
```

How far along a mesh's load is, or [`AssetState.NotLoaded`](abyss.core.assetstate.md) for one that was built rather than loaded.

**Parameters**

- `mesh`

### StateOf

```csharp
public AssetState StateOf(MaterialId material)
```

How far along a material's description is loading, or [`AssetState.NotLoaded`](abyss.core.assetstate.md) for one created from a [`MaterialSpec`](abyss.core.materialspec.md); the material itself exists and draws from the start.

**Parameters**

- `material`

### CreateMesh

```csharp
public MeshId CreateMesh(in MeshData data)
```

Creates a mesh from vertex data, crossing as spans in one call, and returns the id that names it. Checked here, where an error names the caller, not frames later inside wgpu.

**Parameters**

- `data`

**Exceptions**

- `AbyssException`: Assets are not enabled, or the vertex data cannot describe a mesh.

### UpdateMesh

```csharp
public void UpdateMesh(MeshId mesh, in MeshData data)
```

Replaces a mesh made by code with other vertex data, whole, under the same [`MeshId`](abyss.core.meshid.md): every entity drawing it draws the new data from the next frame, its bounds worked out again, and a Mesh Collider 3D of it is made again at the next physics step. Any thread. [`World.MeshRevision`](abyss.core.world.md#meshrevision) counts the replacements.

**Parameters**

- `mesh`
- `data`

**Exceptions**

- `ArgumentException`: The vertex data is not whole triples or pairs.

### MeshRevision

```csharp
public uint MeshRevision(MeshId mesh)
```

How many times `mesh`'s data has been replaced ([`World.UpdateMesh`](abyss.core.world.md#updatemesh)) since it was made: 0 for one never replaced, and for an id that names no mesh. Something made of a mesh at one revision - a collider's shape - is of another mesh at the next. Any thread.

**Parameters**

- `mesh`

### MeshByName

```csharp
public MeshId? MeshByName(string name)
```

The mesh a name refers to, or `null`, which a scene's load reports. The engine's primitives, `Cube`, `Sphere`, `Capsule`, `Cylinder`, `Plane` and `Quad`, are always given in a world with assets, so a scene naming one opens anywhere.

**Parameters**

- `name`

### MeshCarried

```csharp
public MeshId? MeshCarried(ulong entity)
```

What mesh an entity carries, material or no material, or `null` if it carries no `Mesh3d`: `default`, 0, for one holding a mesh the engine did not make, or none - as one added from Add Component holds.

**Parameters**

- `entity`

### MeshGeometry

```csharp
public MeshGeometry? MeshGeometry(MeshId mesh)
```

A mesh's corners and its triangles, three indices into them each, as the engine holds it, imported or made: what a collider of it is made of. `null` for a mesh not loaded yet, not drawn as a list of triangles, or whose data went to the renderer alone.

**Parameters**

- `mesh`

**Exceptions**

- `AbyssException`: The id names no mesh.

### Baked

```csharp
public byte[]? Baked(MeshId mesh, string baker)
```

What `baker` baked of `mesh` as the editor imported its model - from the packs mounted, in a built game, or from beside the model's import - as the baker gave it; null for a mesh of no model's, or one not baked.

**Parameters**

- `mesh`
- `baker`

### CreateMaterial

```csharp
public MaterialId CreateMaterial(MaterialSpec spec)
```

Creates a material and returns the id that names it.

**Parameters**

- `spec`

Start from [`MaterialSpec.Default`](abyss.core.materialspec.md#default), not `default`: a zeroed material is black and fully transparent.

### LoadShader

```csharp
public ShaderId LoadShader(ShaderAddress shader)
```

Reads a shader by its key - `Shaders.Glow` - found by its identity wherever it is, then by its path in the shaders folder; see [`World.LoadShader`](abyss.core.world.md#loadshader).

**Parameters**

- `shader`: The key the build wrote for one of the game's shaders, or a package's.

### CreateMaterial

```csharp
public MaterialId CreateMaterial(ShaderId shader)
```

Makes a material that runs a shader, its values what the shader says they start as.

**Parameters**

- `shader`

**Exceptions**

- `AbyssException`: No shader has that id, or it was released and has gone.

An ordinary [`MaterialId`](abyss.core.materialid.md): given to an entity by [`CommandBuffer.SetMaterial`](abyss.core.commandbuffer.md#setmaterial) or [`CommandBuffer.SetMesh`](abyss.core.commandbuffer.md#setmesh), copied by [`World.CopyMaterial`](abyss.core.world.md#copymaterial) and let go of by [`World.Release`](abyss.core.world.md#release-2). Its values are set by the keys the build writes from the shader - [`World.Set`](abyss.core.world.md#sett) and [`World.SetTexture`](abyss.core.world.md#settexture) with `Shaders.Glow.Speed` - or by the names it gives them, [`World.SetFloat`](abyss.core.world.md#setfloat), [`World.SetVector`](abyss.core.world.md#setvector), [`World.SetColor`](abyss.core.world.md#setcolor) and [`World.SetTexture`](abyss.core.world.md#settexture-1), rather than by a [`MaterialSpec`](abyss.core.materialspec.md), which only Bevy's own surface has.

### ShaderOf

```csharp
public ShaderId? ShaderOf(MaterialId material)
```

The shader a material runs, or null for one that is Bevy's own surface.

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: No material has that id.

### LayoutOf

```csharp
public ShaderLayout LayoutOf(ShaderId shader)
```

What a shader takes.

**Parameters**

- `shader`

**Exceptions**

- `AbyssException`: No shader has that id, or it was released and has gone.

### Set\<T\>

```csharp
public void Set<T>(MaterialId material, ShaderParameter<T> parameter, T value) where T : unmanaged
```

Sets a material's value by its key, which the build writes from the shader: `world.Set(material, Shaders.Glow.Speed, 2f)`. A vector is all of it, a matrix row by row as [`World.SetMatrix`](abyss.core.world.md#setmatrix) takes one.

**Type parameters**

- `T`

**Parameters**

- `material`
- `parameter`
- `value`

**Exceptions**

- `AbyssException`: The material runs no shader, or one that does not take this value: a key of another shader's.

For everything drawn with the material, as [`World.UpdateMaterial`](abyss.core.world.md#updatematerial) is: to change one entity's alone, give it a copy first ([`World.CopyMaterial`](abyss.core.world.md#copymaterial)). Makes no garbage, so a system may set it every frame. A [`Color`](abyss.core.color.md) is converted to the linear numbers the shader reads, and a color of three leaves out its alpha.

### Get\<T\>

```csharp
public T Get<T>(MaterialId material, ShaderParameter<T> parameter) where T : unmanaged
```

What a material's value holds, by its key: `world.Get(material, Shaders.Glow.Speed)`.

**Type parameters**

- `T`

**Parameters**

- `material`
- `parameter`

**Exceptions**

- `AbyssException`: As [`World.Set`](abyss.core.world.md#sett).

### SetTexture

```csharp
public void SetTexture(MaterialId material, ShaderTexture texture, ImageId? image)
```

Sets a material's texture by its key, or clears it to none: `world.SetTexture(material, Shaders.Water.Ripples, image)`.

**Parameters**

- `material`
- `texture`
- `image`

**Exceptions**

- `AbyssException`: As [`World.SetTexture`](abyss.core.world.md#settexture-1).

### SetFloat

```csharp
public void SetFloat(MaterialId material, string name, float value)
```

Sets a material's value of one float, by the name its shader gives it.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: The material runs no shader, its shader takes no value of that name, or the value is not one number.

For everything drawn with the material, as [`World.UpdateMaterial`](abyss.core.world.md#updatematerial) is.

### SetInt

```csharp
public void SetInt(MaterialId material, string name, int value)
```

Sets a material's value of one 32-bit integer, signed or not, by name.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat).

### SetVector

```csharp
public void SetVector(MaterialId material, string name, Vector4 value)
```

Sets a material's vector value, by name: as many of the vector's numbers as the value holds.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat), or a value that is not a vector of floats.

A `vec2` takes X and Y, a `vec3` X, Y and Z, a `vec4` all four.

### SetColor

```csharp
public void SetColor(MaterialId material, string name, Color color)
```

Sets a material's color, by name: red, green, blue, and alpha where it has one.

**Parameters**

- `material`
- `name`
- `color`

**Exceptions**

- `AbyssException`: As [`World.SetVector`](abyss.core.world.md#setvector).

A material holds its colors linear, as its shader reads them, so this converts: what [`World.SetVector`](abyss.core.world.md#setvector) sets is given linear.

### SetMatrix

```csharp
public void SetMatrix(MaterialId material, string name, Matrix4x4 value)
```

Sets a material's 4x4 matrix value, by name, row by row as .NET writes a matrix.

**Parameters**

- `material`
- `name`
- `value`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat), or a value that is not a 4x4 matrix.

WGSL's matrices are columns, so this crosses the transpose: what a shader multiplies a column vector by is what `Vector4.Transform` does here.

### GetFloat

```csharp
public float GetFloat(MaterialId material, string name)
```

What a material's float value holds, by name.

**Parameters**

- `material`
- `name`

**Exceptions**

- `AbyssException`: As [`World.SetFloat`](abyss.core.world.md#setfloat).

### GetVector

```csharp
public Vector4 GetVector(MaterialId material, string name)
```

What a material's vector value holds, by name, its numbers past the value's zero.

**Parameters**

- `material`
- `name`

**Exceptions**

- `AbyssException`: As [`World.SetVector`](abyss.core.world.md#setvector).

### GetColor

```csharp
public Color GetColor(MaterialId material, string name)
```

What a material's color holds, by name: opaque where the color has no alpha.

**Parameters**

- `material`
- `name`

**Exceptions**

- `AbyssException`: As [`World.SetVector`](abyss.core.world.md#setvector).

### SetTexture

```csharp
public void SetTexture(MaterialId material, string name, ImageId? image)
```

Gives a material's texture an image, by the name its shader binds it by; null takes it away.

**Parameters**

- `material`
- `name`
- `image`

**Exceptions**

- `AbyssException`: The material runs no shader, its shader binds no texture of that name, or no image has that id.

A slot with no image samples white.

### SetAlphaMode

```csharp
public void SetAlphaMode(MaterialId material, AlphaKind alpha)
```

Says how a material running a shader is drawn over what is behind it, as [`MaterialSpec.Transparency`](abyss.core.materialspec.md#transparency) does for Bevy's own surface: opaque, as it starts; cut out ([`AlphaKind.Mask`](abyss.core.alphakind.md)), where its shader `discard`s a pixel; or blended, premultiplied, added or multiplied, drawn after everything opaque.

**Parameters**

- `material`
- `alpha`

**Exceptions**

- `AbyssException`: The material runs no shader, or the mode is none there is.

**A cut-out material casts the shadow of what it keeps:** its depth and shadows are drawn with its own shader, Bevy's `PREPASS_PIPELINE` defined, discarding as its main pass does (the Lit Shader template shows how); every other material's with Bevy's own. A UI material is always blended.

### AlphaModeOf

```csharp
public AlphaKind AlphaModeOf(MaterialId material)
```

How a material running a shader is drawn over what is behind it; see [`World.SetAlphaMode`](abyss.core.world.md#setalphamode).

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: The material runs no shader.

### SetDoubleSided

```csharp
public void SetDoubleSided(MaterialId material, bool on)
```

Says whether a material running a shader is drawn from both sides, as Bevy's own surface's [`MaterialSpec.DoubleSided`](abyss.core.materialspec.md#doublesided) does: its back faces drawn too, in its shadows as well, where one drawn from one side, as it starts, has them culled.

**Parameters**

- `material`
- `on`

**Exceptions**

- `AbyssException`: The material runs no shader.

A back face takes the normal of its front: a shader lighting one turns it round, as the Lit Shader template does with `pbr_functions::prepare_world_normal`.

### IsDoubleSided

```csharp
public bool IsDoubleSided(MaterialId material)
```

Whether a material running a shader is drawn from both sides; see [`World.SetDoubleSided`](abyss.core.world.md#setdoublesided).

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: The material runs no shader.

### CopyMaterial

```csharp
public MaterialId CopyMaterial(MaterialId material)
```

Makes a material that starts as a copy of another, sharing its textures, so one entity can look different: every entity drawn with a material shares it, so [`World.UpdateMaterial`](abyss.core.world.md#updatematerial) changes them all. A copy of a file's material keeps the file's path until it is changed.

**Parameters**

- `material`: The material to copy.

**Returns** The copy's id.

**Exceptions**

- `AbyssException`: No material has that id, or it was released and is gone.

```csharp
MaterialId shared = context.Assets.MaterialOf(cube)!.Value;
MaterialId mine = context.Assets.CopyMaterial(shared);
context.Assets.UpdateMaterial(mine, context.Assets.SpecOf(mine) with { BaseColor = new Color(1f, 0.2f, 0.2f) });
context.Commands.SetMaterial(cube, mine);
context.Assets.Release(mine);   // the cube keeps it, and it goes when the cube does
```

### SpecOf

```csharp
public MaterialSpec SpecOf(MaterialId material)
```

What a material was created from, as it was described: the caller's intent, kept by the engine, not whatever a system changed the material to since.

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: No material has that id.

### UpdateMaterial

```csharp
public void UpdateMaterial(MaterialId material, MaterialSpec spec)
```

Changes a material that already exists, for everything drawn with it at once, as they share it.

**Parameters**

- `material`: Which material.
- `spec`: What it should be from now on.

**Exceptions**

- `AbyssException`: No material has that id, the spec names a texture that does not exist, or its [`MaterialSpec.Transparency`](abyss.core.materialspec.md#transparency) is not a rule this build names.

The whole spec crosses in one call: start from [`World.SpecOf`](abyss.core.world.md#specof) and change what you mean to. A material read from a file stops being the file's: [`World.PathOf`](abyss.core.world.md#pathof-3) answers empty, so a scene records the numbers, and a load still waiting is canceled so it cannot undo the edit.

### MeshOf

```csharp
public (MeshId Mesh, MaterialId Material)? MeshOf(ulong entity)
```

What mesh and material an entity is drawn with, or `null` if it has none, or one the engine did not create, such as a plugin's, which has no id here.

**Parameters**

- `entity`

### MaterialOf

```csharp
public MaterialId? MaterialOf(ulong entity)
```

What material an entity is drawn with, mesh or no mesh, or `null` if it has none or one the engine did not make; see [`World.MeshOf`](abyss.core.world.md#meshof).

**Parameters**

- `entity`

### CreateImage

```csharp
public ImageId CreateImage(int width, int height, ReadOnlySpan<byte> rgba, ImageColor color = Srgb)
```

**Parameters**

- `width`
- `height`
- `rgba`
- `color`

### CreateRenderTexture

```csharp
public ImageId CreateRenderTexture(int width, int height, bool hdr = false, bool mipmaps = false)
```

Makes a render texture with no file: a picture a camera draws into, given to it with [`WorldCameras.SetTexture`](abyss.core.worldcameras.md#settexture), which a material, a UI image or a sprite shows as it shows any image - a picture-in-picture, a split screen, a portrait. Empty until a camera draws into it. A `.rtex` file makes one the editor can name in a material and a camera's Target Texture.

**Parameters**

- `width`: Pixels across, 1 to [`Assets.LargestImage`](abyss.core.assets.md#largestimage).
- `height`: Pixels down, 1 to [`Assets.LargestImage`](abyss.core.assets.md#largestimage).
- `hdr`: Whether it holds colors brighter than white, 16 bits a channel; 8 bits a channel in sRGB otherwise.
- `mipmaps`: Whether it has mipmaps, made again from each picture its cameras draw, so it is smooth where it is shown small or far away; 16 bits a channel then.

**Exceptions**

- `AbyssException`: A side is zero or larger than [`Assets.LargestImage`](abyss.core.assets.md#largestimage).

### UpdateImage

```csharp
public void UpdateImage(ImageId image, int width, int height, ReadOnlySpan<byte> rgba)
```

**Parameters**

- `image`
- `width`
- `height`
- `rgba`

### SetImageSampling

```csharp
public void SetImageSampling(ImageId image, ImageSampling sampling)
```

Tells an image made from pixels how to be drawn: its filter and wrap, and mipmaps made of its pixels - each the average of the two by two above it, in light, weighted by how much shows, so a cut-out's clear texels do not darken its edges. Kept for every pixels [`UpdateImage`](abyss.core.world.md#updateimage) gives it after, its mipmaps made of them again; an image made from pixels starts blended, tiled and with no mipmaps.

**Parameters**

- `image`
- `sampling`

**Exceptions**

- `AbyssException`: No image has that id, it is a file still being read, it was read from a file (whose import settings say how it is drawn), or the filter, wrap or anisotropy is none there is.

### PixelsOf

```csharp
public ImagePixels PixelsOf(ImageId image)
```

An image's pixels, its first level, four bytes a texel: a texture a game composes into another, or reads a map out of. A compressed import is decoded from its blocks, so what is read is what is drawn, in the editor and in a built game alike - import a texture Uncompressed to read the very pixels it was painted with. One channel reads as its red.

**Parameters**

- `image`

**Exceptions**

- `AbyssException`: No image has that id, or it is still being read - await [`GameCode.Loaded`](abyss.core.gamecode.md#loaded-3) first.

### Release

```csharp
public void Release(MeshId mesh)
```

Lets go of a mesh: the world stops keeping it, and it goes as the frame ends once nothing is drawn with it, after which its id is refused and [`World.StateOf`](abyss.core.world.md#stateof-3) says [`AssetState.Unloaded`](abyss.core.assetstate.md). So a level lets go of what it loaded, and what another draws stays.

**Parameters**

- `mesh`

**Exceptions**

- `AbyssException`: It was let go of already, or the world never gave out that id.

### Release

```csharp
public void Release(MaterialId material)
```

Lets go of a material, which stays while anything is drawn with it ([`World.Release`](abyss.core.world.md#release-1)): a copy put on an entity and let go of at once goes with the entity. See [`World.CopyMaterial`](abyss.core.world.md#copymaterial).

**Parameters**

- `material`

**Exceptions**

- `AbyssException`: It was let go of already, or the world never gave out that id.

### Release

```csharp
public void Release(ImageId image)
```

Lets go of an image: it stays while a material uses it. See [`World.Release`](abyss.core.world.md#release-1).

**Parameters**

- `image`

**Exceptions**

- `AbyssException`: It was let go of already, or the world never gave out that id.

### Release

```csharp
public void Release(ShaderId shader)
```

Lets go of a shader: it stays while a material runs it. See [`World.Release`](abyss.core.world.md#release-1).

**Parameters**

- `shader`

**Exceptions**

- `AbyssException`: It was let go of already, or the world never gave out that id.

### LoadPrefab

```csharp
public PrefabId LoadPrefab(PrefabAddress prefab)
```

Starts loading a prefab or a model by its key - `Addresses.Pyramid` - found by its identity wherever it is, then by its address.

**Parameters**

- `prefab`: The key the build wrote for an addressable prefab or model.

### LoadPrefab

```csharp
public PrefabId LoadPrefab(PrefabRef prefab)
```

Starts loading the prefab a component names. See [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

**Parameters**

- `prefab`: What the component holds: a prefab's or a model's identity.

**Exceptions**

- `ArgumentException`: It names no prefab.

### Data\<T\>

```csharp
public T Data<T>(AssetRef<T> asset) where T : unmanaged
```

The data asset `asset` names, read the first time it is asked for - from the pack the game plays from, or its file - and kept: a copy of its struct.

**Type parameters**

- `T`

**Parameters**

- `asset`

**Exceptions**

- `InvalidOperationException`: `T` is no kind of data asset registered here, or the asset is another kind, or cannot be read.

Safe from any system, parallel ones included: a read is made once, under the world's assets. A field its file cannot say is what it starts as, and said once in the log.

### TryData\<T\>

```csharp
public bool TryData<T>(AssetRef<T> asset, out T value) where T : unmanaged
```

The data asset `asset` names, as [`World.Data`](abyss.core.world.md#datat) reads it; false where it names nothing or nothing that can be read.

**Type parameters**

- `T`

**Parameters**

- `asset`
- `value`

### Data\<T\>

```csharp
public T Data<T>(DataAddress<T> key) where T : unmanaged
```

The data asset a key names, `Addresses.Items.Data.Sword`, read the first time it is asked for and kept, as [`World.Data`](abyss.core.world.md#datat) reads one: a copy of its struct.

**Type parameters**

- `T`

**Parameters**

- `key`

**Exceptions**

- `InvalidOperationException`: `T` is no kind of data asset registered here, or the asset is another kind, or cannot be read.

Safe from any system, parallel ones included.

### TryData\<T\>

```csharp
public bool TryData<T>(DataAddress<T> key, out T value) where T : unmanaged
```

The data asset a key names, as [`World.Data`](abyss.core.world.md#datat-1) reads it; false where it names nothing or nothing that can be read.

**Type parameters**

- `T`

**Parameters**

- `key`
- `value`

### LoadPrefabs

```csharp
public IReadOnlyList<PrefabId> LoadPrefabs(LabelName label)
```

Starts loading every addressable prefab and model carrying a label, by the label's name the build wrote - `Labels.Animals`; see [`World.LoadPrefabs`](abyss.core.world.md#loadprefabs-1).

**Parameters**

- `label`: The label.

### LoadPrefab

```csharp
public PrefabId LoadPrefab(AssetGuid prefab)
```

Starts loading a prefab by its identity, which finds it wherever it has been moved. See [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

**Parameters**

- `prefab`: The prefab's or the model's identity.

### StateOf

```csharp
public AssetState StateOf(PrefabId prefab)
```

How far a prefab's load is: [`AssetState.Loading`](abyss.core.assetstate.md) until it and what it is drawn with are here, [`AssetState.Loaded`](abyss.core.assetstate.md), [`AssetState.Failed`](abyss.core.assetstate.md) when it cannot be read - the log says why - and [`AssetState.Unloaded`](abyss.core.assetstate.md) once every load of it is given back.

**Parameters**

- `prefab`

### Release

```csharp
public void Release(PrefabId prefab)
```

Gives back one load of a prefab. With the last - and once every instance waiting for it is built - the prefab goes, and what it is drawn with goes as the instances made of it do.

**Parameters**

- `prefab`

**Exceptions**

- `InvalidOperationException`: Every load of it was given back already, or it was never loaded.

### LoadClip

```csharp
public ClipId LoadClip(ClipAddress clip)
```

Starts loading a clip by its key - a model's, `Addresses.Fox.Walk`, or a clip file's - found by its identity wherever it is, then by its address.

**Parameters**

- `clip`: The key the build wrote for a clip of an addressable model, or an addressable clip file.

### StateOf

```csharp
public AssetState StateOf(ClipId clip)
```

How far along a clip's load is.

**Parameters**

- `clip`

### Release

```csharp
public void Release(ClipId clip)
```

Lets go of one load of a clip; what plays it plays it on, and it goes once nothing does.

**Parameters**

- `clip`

### LoadAudioClip

```csharp
public AudioClipId LoadAudioClip(AudioAddress clip)
```

Starts loading a sound clip by its key - `Addresses.Audio.Hit` - found by its identity wherever it is, then by its address.

**Parameters**

- `clip`: The key the build wrote for an addressable sound.

### LoadAudioClip

```csharp
public AudioClipId LoadAudioClip(AudioClipRef clip)
```

Starts loading the sound clip a component names, found by its identity wherever it is. See [`World.LoadAudioClip`](abyss.core.world.md#loadaudioclip).

**Parameters**

- `clip`: What the component holds: a sound clip's identity.

**Exceptions**

- `ArgumentException`: It names no clip.

### StateOf

```csharp
public AssetState StateOf(AudioClipId clip)
```

How far along a clip's load is.

**Parameters**

- `clip`

### Release

```csharp
public void Release(AudioClipId clip)
```

Lets go of one load of a clip; what plays it plays it on, and it goes once nothing holds it.

**Parameters**

- `clip`
