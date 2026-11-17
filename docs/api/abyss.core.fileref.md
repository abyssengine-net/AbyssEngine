# FileRef

Struct in `Abyss.Core`, from `Abyss.Core`.

A file a component names that the engine has no kind of its own for — what a package bakes and reads back itself, a navmesh — kept by its identity, which the inspector's slot is given by dragging the file onto it from the Project panel, or by the code that made the file.

```csharp
public readonly struct FileRef
```

## Remarks

**An identity, not a path**, so moving or renaming the file never breaks it: a scene writes the path beside it, which is what it falls back on when the identity is not found. A built game's pack carries every file a scene's reference reaches, as it is, and [`World.ReadFile`](abyss.core.world.md#readfile) reads it from there, or from the project's folders while the game is edited or played from them.

**Which files a slot takes** is said by [`FileKindAttribute`](abyss.core.filekindattribute.md) on the field: those ending in its extension. Sixteen bytes, described as one field of two whole numbers, as a [`PrefabRef`](abyss.core.prefabref.md) is.

## Constructors

### FileRef

```csharp
public FileRef(AssetGuid id)
```

A reference to the file of `id`.

**Parameters**

- `id`

## Properties

### None

```csharp
public static FileRef None { get; }
```

No file.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether this names no file.

### Id

```csharp
public AssetGuid Id { get; }
```

The file's identity; [`AssetGuid.None`](abyss.core.assetguid.md#none) for none.

## Methods

### Equals

```csharp
public bool Equals(FileRef other)
```

**Parameters**

- `other`

### Equals

```csharp
public override bool Equals(object? obj)
```

**Parameters**

- `obj`

### GetHashCode

```csharp
public override int GetHashCode()
```

### ToString

```csharp
public override string ToString()
```

The identity, or `none`.

## Operators

### operator ==

```csharp
public static bool operator ==(FileRef left, FileRef right)
```

Two references to one file.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(FileRef left, FileRef right)
```

Two references to different files.

**Parameters**

- `left`
- `right`
