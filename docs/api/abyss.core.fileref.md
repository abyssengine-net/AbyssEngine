# FileRef

Struct in `Abyss.Core`, from `Abyss.Core`.

A file a component refers to that the engine has no asset kind for (what a package bakes and reads back itself, such as a navmesh), stored by identity; the Inspector's slot takes the file dragged from the Project panel, or the code that made the file sets it.

```csharp
public readonly struct FileRef
```

## Remarks

It stores an identity, not a path, so moving or renaming the file never breaks it; a scene also writes the path, used when the identity is not found. A built game's pack carries every file a scene's references reach, as is, and [`World.ReadFile`](abyss.core.world.md#readfile) reads it from there, or from the project folders while the game is edited or played from them. [`FileKindAttribute`](abyss.core.filekindattribute.md) on the field sets which files a slot accepts: those with its extension. It is sixteen bytes, described as one field of two integers, like a [`PrefabRef`](abyss.core.prefabref.md).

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
