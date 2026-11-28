# LayerMatrix

Struct in `Abyss.Core`, from `Abyss.Core`.

Which of a project's 32 layers meet which: a tick for each pair, the same both ways - Default and Player meet, or neither meets the other. What Physics 2D's settings say collides, shown in Project Settings as a triangle of ticks by the layers' names.

```csharp
public struct LayerMatrix
```

## Remarks

Held as a row a layer, each the [`LayerMask`](abyss.core.layermask.md) of the layers it meets, so what one layer meets is one mask to test a contact's other layer against. `default` is [`LayerMatrix.None`](abyss.core.layermatrix.md#none); settings start from [`LayerMatrix.All`](abyss.core.layermatrix.md#all).

## Properties

### All

```csharp
public static LayerMatrix All { get; }
```

Every layer meeting every other, and itself.

### None

```csharp
public static LayerMatrix None { get; }
```

No layer meeting any.

## Methods

### Meet

```csharp
public readonly bool Meet(int layer, int other)
```

Whether layers `layer` and `other` meet.

**Parameters**

- `layer`
- `other`

**Exceptions**

- `ArgumentOutOfRangeException`: A number is not one of the 32.

### MetBy

```csharp
public readonly LayerMask MetBy(int layer)
```

The layers `layer` meets.

**Parameters**

- `layer`

**Exceptions**

- `ArgumentOutOfRangeException`: The number is not one of the 32.

### Set

```csharp
public void Set(int layer, int other, bool meet)
```

Has layers `layer` and `other` meet, or not, both ways.

**Parameters**

- `layer`
- `other`
- `meet`

**Exceptions**

- `ArgumentOutOfRangeException`: A number is not one of the 32.

### Equals

```csharp
public readonly bool Equals(LayerMatrix other)
```

**Parameters**

- `other`

### Equals

```csharp
public override readonly bool Equals(object? obj)
```

**Parameters**

- `obj`

### GetHashCode

```csharp
public override readonly int GetHashCode()
```

## Operators

### operator ==

```csharp
public static bool operator ==(LayerMatrix left, LayerMatrix right)
```

Whether two say the same of every pair.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(LayerMatrix left, LayerMatrix right)
```

Whether two say otherwise of a pair.

**Parameters**

- `left`
- `right`
