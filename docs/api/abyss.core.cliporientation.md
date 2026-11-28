# ClipOrientation

Record in `Abyss.Core`, from `Abyss.Core`.

A track of orientations on a clip: what under the animator it turns, by its [`ClipOrientation.Path`](abyss.core.cliporientation.md#path), and keys that are each a whole rotation, gone between the shortest way - a pose a free turn made, which angles would wobble between. A turn keyed as angles is three of a clip's curves instead, `Transform.rotation.x`, `.y` and `.z` in degrees, the inspector's; where a clip has both for one object, the engine turns it by its orientations. Either way the engine plays a turn as a rotation, and mixes clips' turns the shortest way. A game's turn, a component's Quaternion field ([`FieldHint.Turn`](abyss.core.fieldhint.md#turn)), is keyed so too, the track naming it by its [`ClipOrientation.Field`](abyss.core.cliporientation.md#field).

```csharp
public record ClipOrientation
```

## Constructors

### ClipOrientation

```csharp
public ClipOrientation(bool Smooth, IReadOnlyList<OrientationKey> Keys)
```

A track of orientations on a clip: what under the animator it turns, by its [`ClipOrientation.Path`](abyss.core.cliporientation.md#path), and keys that are each a whole rotation, gone between the shortest way - a pose a free turn made, which angles would wobble between. A turn keyed as angles is three of a clip's curves instead, `Transform.rotation.x`, `.y` and `.z` in degrees, the inspector's; where a clip has both for one object, the engine turns it by its orientations. Either way the engine plays a turn as a rotation, and mixes clips' turns the shortest way. A game's turn, a component's Quaternion field ([`FieldHint.Turn`](abyss.core.fieldhint.md#turn)), is keyed so too, the track naming it by its [`ClipOrientation.Field`](abyss.core.cliporientation.md#field).

**Parameters**

- `Smooth`: Whether it is smooth between its keys rather than the shortest way at an even pace, where a key says nothing itself.
- `Keys`: Its keys, in the order of their times.

## Properties

### Smooth

```csharp
public bool Smooth { get; init; }
```

Whether it is smooth between its keys rather than the shortest way at an even pace, where a key says nothing itself.

### Keys

```csharp
public IReadOnlyList<OrientationKey> Keys { get; init; }
```

Its keys, in the order of their times.

### Path

```csharp
public string Path { get; init; }
```

What it turns: the names from the animator down to it with a `/` between them; empty for the animator itself.

### Field

```csharp
public string? Field { get; init; }
```

The turn it keys there: a game's, `Acme.Game.Gait.Aim`; null for a transform's rotation.

## Methods

### EaseOf

```csharp
public KeyEase EaseOf(OrientationKey key)
```

How it goes on from a key: as the key says, or, where it says nothing, as the track does.

**Parameters**

- `key`

### Sample

```csharp
public Quaternion Sample(float time)
```

The rotation at `time`, as the engine works it out: its first key's before it and its last's after it, and between two keys as the first of them goes on ([`ClipOrientation.EaseOf`](abyss.core.cliporientation.md#easeof)): its rotation held exactly, the shortest way at an even pace, or smooth, a cubic through the keys either side as a curve's is, made of unit length.

**Parameters**

- `time`: Seconds from the clip's start.

### Equals

```csharp
public bool Equals(ClipOrientation? other)
```

Whether two say the same: the same path, field and smoothness, and the same keys.

**Parameters**

- `other`

### GetHashCode

```csharp
public override int GetHashCode()
```
