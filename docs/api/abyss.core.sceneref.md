# SceneRef

Struct in `Abyss.Core`, from `Abyss.Core`.

A scene a component names - the level a door leads to - kept by its identity, which the inspector's slot is given by dragging a `.scene` onto it from the Project panel.

```csharp
public readonly struct SceneRef
```

## Remarks

**An identity, not a path**, so moving or renaming the file never breaks it: a scene writes the path beside it, which is what it falls back on when the identity is not found. Nothing is loaded by holding one; [`SceneAccess.Load`](abyss.core.sceneaccess.md#load-1) loads it.

**A build packs the scene it names**, as every reference's file: one in no group goes into the pack of the scene that names it, the main pack for one in Build Settings, and one an addressable group holds stays in that group's pack.

**Sixteen bytes, described as one field of two whole numbers**, as a [`PrefabRef`](abyss.core.prefabref.md) is.

## Constructors

### SceneRef

```csharp
public SceneRef(AssetGuid id)
```

A reference to the scene of `id`.

**Parameters**

- `id`

## Properties

### None

```csharp
public static SceneRef None { get; }
```

No scene.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether this names no scene.

### Id

```csharp
public AssetGuid Id { get; }
```

The scene's identity; [`AssetGuid.None`](abyss.core.assetguid.md#none) for none.

## Methods

### Equals

```csharp
public bool Equals(SceneRef other)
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
public static bool operator ==(SceneRef left, SceneRef right)
```

Two references to one scene.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(SceneRef left, SceneRef right)
```

Two references to different scenes.

**Parameters**

- `left`
- `right`
