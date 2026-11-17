# ControllerState

Class in `Abyss.Core`, from `Abyss.Core`.

One state of a layer.

```csharp
public sealed class ControllerState
```

## Properties

### Name

```csharp
public string Name { get; set; }
```

Its name, which fades and a game's code know it by.

### When

```csharp
public string When { get; set; }
```

When it may play; empty for always.

### Clip

```csharp
public string Clip { get; set; }
```

The clip it plays, `models/hero.glb#Walk` or a clip file, `sprites/coin.anim`, or empty for none or a blend space.

### Model

```csharp
public AssetGuid Model { get; set; }
```

The identity of the file the clip is in, its model or its clip file, or [`AssetGuid.None`](abyss.core.assetguid.md#none).

### Speed

```csharp
public float Speed { get; set; }
```

How fast it plays its clip, 1 as it was made.

### Leaves

```csharp
public Leaving Leaves { get; set; }
```

When it may be left.

### After

```csharp
public float After { get; set; }
```

How long it plays at least, in seconds, where it leaves [`Leaving.After`](abyss.core.leaving.md).

### Blend

```csharp
public BlendSpace? Blend { get; set; }
```

The blend space it plays rather than a clip; null for none.

## Methods

### Copy

```csharp
public ControllerState Copy()
```

A copy, for an edit to change without touching this, its blend space copied too.
