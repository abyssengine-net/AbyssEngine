# ImportedPrefab

Class in `Abyss.Core`, from `Abyss.Core`.

A prefab an importer makes ([`ImportContext.AddPrefab`](abyss.core.importcontext.md#addprefab)), described as game code makes entities: a root and what is under it, each with its name, its place, the components it carries and what it is drawn with, or an instance of another prefab. The editor builds it in its world as the import lands and keeps it as a prefab's file, which a scene instances and a game loads as any prefab's.

```csharp
public sealed class ImportedPrefab
```

## Remarks

What an entity is drawn with is named by path - `models/rock.glb#Mesh0/Primitive0`, or `#Rock` for what this import makes itself - or by key.

Each entity's identity in the prefab is worked out from the names on the way to it from the root, so what a scene changes on an instance's parts keeps applying as the file is imported again; two siblings of one name are told apart by their order.

## Constructors

### ImportedPrefab

```csharp
public ImportedPrefab(string name)
```

A prefab of one entity, its root, called `name`.

**Parameters**

- `name`: What the root is called: what an instance of the prefab is called.

## Properties

### Root

```csharp
public PrefabEntity Root { get; }
```

The prefab's root, which everything else is under.

### Count

```csharp
public int Count { get; }
```

How many entities it has, the root and every instance counted once.

## Methods

### Spawn

```csharp
public PrefabEntity Spawn(string name, PrefabEntity? parent = null)
```

An entity called `name` under `parent`, at its parent's place until it is given its own.

**Parameters**

- `name`: What it is called.
- `parent`: What it is under; the root where none is given.

**Exceptions**

- `ArgumentException`: A name of nothing, or a parent of another prefab.

### Instance

```csharp
public PrefabEntity Instance(string prefab, PrefabEntity? parent = null)
```

An instance of a prefab or a model under `parent`: what it is changes as the prefab does, and what is set on it here is laid over its root.

**Parameters**

- `prefab`: The prefab's or the model's path: `props/door.prefab`, or `#Door` for one this import makes.
- `parent`: What it is under; the root where none is given.

### Instance

```csharp
public PrefabEntity Instance(PrefabAddress prefab, PrefabEntity? parent = null)
```

An instance of a prefab or a model, by its key; see [`ImportedPrefab.Instance`](abyss.core.importedprefab.md#instance).

**Parameters**

- `prefab`: The key the build wrote for it: `Addresses.Props.Door`.
- `parent`: What it is under; the root where none is given.

### Set\<T\>

```csharp
public void Set<T>(PrefabEntity entity, in T component) where T : unmanaged
```

Gives an entity a component, or its [`Transform`](abyss.core.transform.md) its place: one of the game's or a package's, its fields as they are given. A second of one kind replaces the first.

**Type parameters**

- `T`: The component: [`Transform`](abyss.core.transform.md), or a struct marked [`AbyssComponentAttribute`](abyss.core.abysscomponentattribute.md), registered in the editor's world as the game's are.

**Parameters**

- `entity`: The entity.
- `component`: Its fields.

### SetMesh

```csharp
public void SetMesh(PrefabEntity entity, string mesh)
```

Draws an entity with a mesh, by path: `models/rock.glb#Mesh0/Primitive0`, or `#Rock` for one this import makes.

**Parameters**

- `entity`
- `mesh`

### SetMesh

```csharp
public void SetMesh(PrefabEntity entity, MeshAddress mesh)
```

Draws an entity with a mesh, by its key.

**Parameters**

- `entity`
- `mesh`

### SetMaterial

```csharp
public void SetMaterial(PrefabEntity entity, string material)
```

Draws an entity's mesh with a material, by path: `materials/stone.mat`, or `#Stone` for one this import makes.

**Parameters**

- `entity`
- `material`

### SetMaterial

```csharp
public void SetMaterial(PrefabEntity entity, MaterialAddress material)
```

Draws an entity's mesh with a material, by its key.

**Parameters**

- `entity`
- `material`

### SetSprite

```csharp
public void SetSprite(PrefabEntity entity, string image, string? slice = null)
```

Has an entity's sprite draw an image, or one of its slices, by path: `sprites/coin.png`, or `#Sheet` for one this import makes.

**Parameters**

- `entity`: The entity.
- `image`: The image.
- `slice`: The slice's name, for an image cut into slices; null for the whole image.

### SetSprite

```csharp
public void SetSprite(PrefabEntity entity, ImageAddress image)
```

Has an entity's sprite draw an image, by its key.

**Parameters**

- `entity`
- `image`

### SetSprite

```csharp
public void SetSprite(PrefabEntity entity, SliceAddress slice)
```

Has an entity's sprite draw a slice, by its key: `Addresses.Coins.Slices.Spin0`.

**Parameters**

- `entity`
- `slice`
