# AudioClipRef

Struct in `Abyss.Core`, from `Abyss.Core`.

A sound clip a component refers to, stored by identity; the Inspector's slot takes a sound file dragged from the Project panel.

```csharp
public readonly struct AudioClipRef
```

## Remarks

It stores an identity, not a path, so moving or renaming the file never breaks it; a scene also writes the path, used when the identity is not found. Holding one loads nothing; [`AssetAccess.LoadAudioClip`](abyss.core.assetaccess.md#loadaudioclip-1) loads it, and a build packs every clip a scene's references name, addressable or not. It is sixteen bytes, described as one field of two integers, like a [`PrefabRef`](abyss.core.prefabref.md) and like the engine's Audio Source stores its clip.

## Constructors

### AudioClipRef

```csharp
public AudioClipRef(AssetGuid id)
```

A reference to the sound clip of `id`.

**Parameters**

- `id`

## Properties

### None

```csharp
public static AudioClipRef None { get; }
```

No clip.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether this names no clip.

### Id

```csharp
public AssetGuid Id { get; }
```

The clip's identity; [`AssetGuid.None`](abyss.core.assetguid.md#none) for none.

## Methods

### Equals

```csharp
public bool Equals(AudioClipRef other)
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
public static bool operator ==(AudioClipRef left, AudioClipRef right)
```

Two references to one clip.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(AudioClipRef left, AudioClipRef right)
```

Two references to different clips.

**Parameters**

- `left`
- `right`
