# ModelClip

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One clip of a model, as its import lists it.

```csharp
public record ModelClip
```

## Constructors

### ModelClip

```csharp
public ModelClip(string Name, float Duration, bool Loops, int Channels, int Keys)
```

One clip of a model, as its import lists it.

**Parameters**

- `Name`: What it is called - what the file calls its take, or `Animation0`, or what its import settings name it - and what a path names it by, `models/fox.gltf#Walk`.
- `Duration`: How long it is, in seconds.
- `Loops`: Whether it loops when nothing says otherwise, as its Loop setting said when it was imported.
- `Channels`: How many channels it has: a node's translation, rotation or scale each.
- `Keys`: How many keys its longest channel has.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What it is called - what the file calls its take, or `Animation0`, or what its import settings name it - and what a path names it by, `models/fox.gltf#Walk`.

### Duration

```csharp
public float Duration { get; init; }
```

How long it is, in seconds.

### Loops

```csharp
public bool Loops { get; init; }
```

Whether it loops when nothing says otherwise, as its Loop setting said when it was imported.

### Channels

```csharp
public int Channels { get; init; }
```

How many channels it has: a node's translation, rotation or scale each.

### Keys

```csharp
public int Keys { get; init; }
```

How many keys its longest channel has.

### Targets

```csharp
public IReadOnlyList<IReadOnlyList<string>> Targets { get; init; }
```

What its channels move, each by its path of names below the model's root, once each: `Dino_Center/Spine1` as `["Dino_Center", "Spine1"]`. Empty from an older import.

### Root

```csharp
public (Vector3 Travel, float Turn)? Root { get; init; }
```

How far its root bone travels from its first frame to its last, in meters in the model's space, and how far it turns about the up axis, in radians: what its root motion would take, taken or not. Null where it moves no root bone.

### Take

```csharp
public string Take { get; init; }
```

The take it is cut from, by the name the file gives it: its own name where it is a take imported whole.

### From

```csharp
public float From { get; init; }
```

Where in its take it starts, in seconds.

### To

```csharp
public float To { get; init; }
```

Where in its take it ends, in seconds.
