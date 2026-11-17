# BlendPoint

Class in `Abyss.Core`, from `Abyss.Core`.

One of a blend space's clips, and where it is placed.

```csharp
public sealed class BlendPoint
```

## Properties

### Clip

```csharp
public string Clip { get; set; }
```

Its clip, `models/hero.glb#Walk`, or empty for none.

### Model

```csharp
public AssetGuid Model { get; set; }
```

The identity of the clip's model, or [`AssetGuid.None`](abyss.core.assetguid.md#none).

### X

```csharp
public float X { get; set; }
```

Where it is along the first field.

### Y

```csharp
public float Y { get; set; }
```

Where it is along the second field, on a plane; 0 on a line.

## Methods

### Copy

```csharp
public BlendPoint Copy()
```

A copy, for an edit to change without touching this.
