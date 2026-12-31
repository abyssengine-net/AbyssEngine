# ModelDescription

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

What an import says of a model besides its meshes - its nodes, materials and textures - read from the description the engine writes beside them; see [`ModelImporter.DescriptionOf`](abyss.core.modelimporter.md#descriptionof).

```csharp
public record ModelDescription
```

## Constructors

### ModelDescription

```csharp
public ModelDescription(string? Scene, IReadOnlyList<int> Roots, IReadOnlyList<ModelNode> Nodes, IReadOnlyList<ModelMesh> Meshes, IReadOnlyList<ModelMaterial> Materials, IReadOnlyList<ModelTexture> Textures)
```

What an import says of a model besides its meshes - its nodes, materials and textures - read from the description the engine writes beside them; see [`ModelImporter.DescriptionOf`](abyss.core.modelimporter.md#descriptionof).

**Parameters**

- `Scene`: The name of the scene the file spawns, if it gives one.
- `Roots`: The nodes at that scene's top, by index into `Nodes`.
- `Nodes`: Every node of the file, in its order.
- `Meshes`: Every mesh of the file, in its order.
- `Materials`: Every material of the file, in its order.
- `Textures`: Every texture of the file, in its order.

## Properties

### Scene

```csharp
public string? Scene { get; init; }
```

The name of the scene the file spawns, if it gives one.

### Roots

```csharp
public IReadOnlyList<int> Roots { get; init; }
```

The nodes at that scene's top, by index into `Nodes`.

### Nodes

```csharp
public IReadOnlyList<ModelNode> Nodes { get; init; }
```

Every node of the file, in its order.

### Meshes

```csharp
public IReadOnlyList<ModelMesh> Meshes { get; init; }
```

Every mesh of the file, in its order.

### Materials

```csharp
public IReadOnlyList<ModelMaterial> Materials { get; init; }
```

Every material of the file, in its order.

### Textures

```csharp
public IReadOnlyList<ModelTexture> Textures { get; init; }
```

Every texture of the file, in its order.

### Clips

```csharp
public IReadOnlyList<ModelClip> Clips { get; init; }
```

Its clips, in the file's order; none for a model with none, or whose clips are left out.

### Skins

```csharp
public IReadOnlyList<ModelSkin> Skins { get; init; }
```

Its skins, in the file's order.

### MorphChannels

```csharp
public int MorphChannels { get; init; }
```

How many of its animations' channels moved a morph target's weights, which are not imported.

### DefaultVertexColors

```csharp
public bool DefaultVertexColors { get; init; }
```

Whether a primitive its file gives no material has vertex colors, which the default material it is drawn with is then multiplied by, as each of [`ModelDescription.Materials`](abyss.core.scenes.modeldescription.md#materials) says of its own in [`SceneMaterial.VertexColors`](abyss.core.scenes.scenematerial.md#vertexcolors).

### Paths

```csharp
public IReadOnlyList<IReadOnlyList<string>> Paths { get; init; }
```

Each node's path of names below its prefab's root, by its place in [`ModelDescription.Nodes`](abyss.core.scenes.modeldescription.md#nodes): what a clip names it by, the root's empty. Empty from an older import.

### RootBone

```csharp
public IReadOnlyList<string>? RootBone { get; init; }
```

The bone its clips' root motion is taken from, by its path of names below the prefab's root: the one its import settings name, or its skeleton's top bone; null for a model with neither.

### Takes

```csharp
public IReadOnlyList<ModelTake> Takes { get; init; }
```

Its takes - the animations its file holds - which its clips are cut from, in the file's order; none from a model imported before they were written down.

### Animated

```csharp
public bool Animated { get; }
```

Whether its prefab has an animator: it has clips, or a skin to play another model's on.

## Methods

### Read

```csharp
public static ModelDescription Read(string file)
```

Reads a description the engine wrote.

**Parameters**

- `file`: The description, its whole path.

**Exceptions**

- `IOException`: It cannot be read.
- `InvalidDataException`: It is not a description this build reads.

### Parse

```csharp
public static ModelDescription Parse(string json)
```

Reads a description from its text.

**Parameters**

- `json`

**Exceptions**

- `InvalidDataException`: It is not a description this build reads.
