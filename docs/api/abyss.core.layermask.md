# LayerMask

Record struct in `Abyss.Core`, from `Abyss.Core`.

Some of a project's 32 layers, a bit each: what a camera draws, and what physics and rays will meet. Made from the layers' numbers, as the game's code names them — `LayerMask.Of(Layers.Player, Layers.Enemy)`.

```csharp
public readonly record struct LayerMask
```

## Constructors

### LayerMask

```csharp
public LayerMask(uint Bits)
```

Some of a project's 32 layers, a bit each: what a camera draws, and what physics and rays will meet. Made from the layers' numbers, as the game's code names them — `LayerMask.Of(Layers.Player, Layers.Enemy)`.

**Parameters**

- `Bits`: A bit for each layer it has: bit 0 Default, bit 31 the last.

## Properties

### Bits

```csharp
public uint Bits { get; init; }
```

A bit for each layer it has: bit 0 Default, bit 31 the last.

### Everything

```csharp
public static LayerMask Everything { get; }
```

Every layer.

### Nothing

```csharp
public static LayerMask Nothing { get; }
```

No layer at all.

## Methods

### Of

```csharp
public static LayerMask Of(params int[] layers)
```

The mask of the layers numbered `layers`.

**Parameters**

- `layers`

**Exceptions**

- `ArgumentOutOfRangeException`: A number is not one of the 32.

### Contains

```csharp
public bool Contains(int layer)
```

Whether it has the layer numbered `layer`.

**Parameters**

- `layer`

**Exceptions**

- `ArgumentOutOfRangeException`: The number is not one of the 32.

### With

```csharp
public LayerMask With(int layer)
```

This and the layer numbered `layer`.

**Parameters**

- `layer`

### Without

```csharp
public LayerMask Without(int layer)
```

This but the layer numbered `layer`.

**Parameters**

- `layer`

## Operators

### operator |

```csharp
public static LayerMask operator |(LayerMask left, LayerMask right)
```

The layers either has.

**Parameters**

- `left`
- `right`

### operator &

```csharp
public static LayerMask operator &(LayerMask left, LayerMask right)
```

The layers both have.

**Parameters**

- `left`
- `right`

### operator ~

```csharp
public static LayerMask operator ~(LayerMask mask)
```

The layers it has not.

**Parameters**

- `mask`
