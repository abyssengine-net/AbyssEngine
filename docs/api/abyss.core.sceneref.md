# SceneRef

Struct in `Abyss.Core`, from `Abyss.Core`.

A scene a component refers to (the level a door leads to), stored by identity; the Inspector's slot takes a `.scene` dragged from the Project panel.

```csharp
public readonly struct SceneRef
```

## Remarks

It stores an identity, not a path, so moving or renaming the file never breaks it; a scene also writes the path, used when the identity is not found. Holding one loads nothing; [`SceneAccess.Load`](abyss.core.sceneaccess.md#load-1) does. A build packs the scene it names, as for every reference: one in no group goes into the pack of the scene naming it, the main pack for a scene in Build Settings, and one in an addressable group stays in that group's pack. It is sixteen bytes, described as one field of two integers, like a [`PrefabRef`](abyss.core.prefabref.md).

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
