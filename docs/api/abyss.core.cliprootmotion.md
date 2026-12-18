# ClipRootMotion

Record in `Abyss.Core`, from `Abyss.Core`.

The root motion a model's clip copied into a clip file brings with it: what its import took out of the root bone. An animator applying root motion moves its entity by it, as by the model's clip.

```csharp
public record ClipRootMotion
```

## Constructors

### ClipRootMotion

```csharp
public ClipRootMotion(IReadOnlyList<RootMotionKey> Keys)
```

The root motion a model's clip copied into a clip file brings with it: what its import took out of the root bone. An animator applying root motion moves its entity by it, as by the model's clip.

**Parameters**

- `Keys`: Its keys, in the order of their times, the first at the clip's start and the last at its end; straight from one to the next.

## Properties

### Keys

```csharp
public IReadOnlyList<RootMotionKey> Keys { get; init; }
```

Its keys, in the order of their times, the first at the clip's start and the last at its end; straight from one to the next.

### FromTop

```csharp
public bool FromTop { get; init; }
```

Whether it was taken from the node a file of clips alone folded into its model's root, as such a file folds its hips: it moves an entity only where that node lands on a bone of the model played.

## Methods

### Equals

```csharp
public bool Equals(ClipRootMotion? other)
```

Whether two say the same: the same keys, taken from the same node.

**Parameters**

- `other`

### GetHashCode

```csharp
public override int GetHashCode()
```
