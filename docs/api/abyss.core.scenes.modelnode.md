# ModelNode

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One node of a model: an entity of its prefab.

```csharp
public record ModelNode
```

## Constructors

### ModelNode

```csharp
public ModelNode(string Name, Vector3 Translation, Quaternion Rotation, Vector3 Scale, int? Mesh, IReadOnlyList<int> Children)
```

One node of a model: an entity of its prefab.

**Parameters**

- `Name`: What the file calls it, or `GltfNode3`, as Bevy's loader names one it does not.
- `Translation`: Where it is in its parent, its axes turned and its Scale Factor applied as the import's were.
- `Rotation`: How it is turned in its parent.
- `Scale`: How it is scaled in its parent.
- `Mesh`: The mesh it draws, by index into [`ModelDescription.Meshes`](abyss.core.scenes.modeldescription.md#meshes).
- `Children`: Its children, by index into [`ModelDescription.Nodes`](abyss.core.scenes.modeldescription.md#nodes).

## Properties

### Name

```csharp
public string Name { get; init; }
```

What the file calls it, or `GltfNode3`, as Bevy's loader names one it does not.

### Translation

```csharp
public Vector3 Translation { get; init; }
```

Where it is in its parent, its axes turned and its Scale Factor applied as the import's were.

### Rotation

```csharp
public Quaternion Rotation { get; init; }
```

How it is turned in its parent.

### Scale

```csharp
public Vector3 Scale { get; init; }
```

How it is scaled in its parent.

### Mesh

```csharp
public int? Mesh { get; init; }
```

The mesh it draws, by index into [`ModelDescription.Meshes`](abyss.core.scenes.modeldescription.md#meshes).

### Children

```csharp
public IReadOnlyList<int> Children { get; init; }
```

Its children, by index into [`ModelDescription.Nodes`](abyss.core.scenes.modeldescription.md#nodes).

### Camera

```csharp
public ModelCamera? Camera { get; init; }
```

The camera it carries, where it is one and its model's cameras are imported; looking down its -Z.
