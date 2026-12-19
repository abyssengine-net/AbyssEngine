# WorldSplines

Struct in `Abyss.Core`, from `Abyss.Core`.

Splines, as a game reads them from its code: the place and the way along an entity's `Spline` at a distance, its length and the distance nearest a point, all in the world; and its knots, set and read.

```csharp
public readonly struct WorldSplines
```

## Remarks

A distance along a spline is in the world's units, however its entity is scaled. An open spline's distances stop at its ends, and a closed one's go round, so a distance that only grows rides a closed one forever. What is read follows the spline and its entity at once; the engine measures a spline again only after either changes, so a still one costs little however much is read of it.

## Constructors

### WorldSplines

```csharp
public WorldSplines(World world)
```

Splines, as a game reads them from its code: the place and the way along an entity's `Spline` at a distance, its length and the distance nearest a point, all in the world; and its knots, set and read.

**Parameters**

- `world`: The world they are in.

A distance along a spline is in the world's units, however its entity is scaled. An open spline's distances stop at its ends, and a closed one's go round, so a distance that only grows rides a closed one forever. What is read follows the spline and its entity at once; the engine measures a spline again only after either changes, so a still one costs little however much is read of it.

## Methods

### At

```csharp
public SplinePoint At(ulong entity, float distance)
```

Where the Spline on an entity is `distance` along, and the way it goes there, in the world: stopped at its ends where it is open, round again where it is closed.

**Parameters**

- `entity`
- `distance`

**Exceptions**

- `AbyssException`: The id packs no entity, the entity is gone, or it carries no Spline.

### Length

```csharp
public float Length(ulong entity)
```

How long the Spline on an entity is, in the world's units.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The id packs no entity, the entity is gone, or it carries no Spline.

### Nearest

```csharp
public float Nearest(ulong entity, Vector3 position)
```

How far along the Spline on an entity the place on it nearest `position` in the world is.

**Parameters**

- `entity`
- `position`

**Exceptions**

- `AbyssException`: The id packs no entity, the entity is gone, or it carries no Spline.

### SetKnots

```csharp
public void SetKnots(ulong entity, ReadOnlySpan<SplineKnot> knots)
```

Gives the Spline on an entity the knots `knots`, in its entity's space.

**Parameters**

- `entity`
- `knots`

**Exceptions**

- `AbyssException`: A knot's mode is none of [`KnotMode`](abyss.core.knotmode.md)'s (`AbyssStatus.UnknownKnotMode`), the id packs no entity, the entity is gone, or it carries no Spline.

### Knots

```csharp
public int Knots(ulong entity, Span<SplineKnot> into)
```

Reads the knots of the Spline on an entity into `into`, as many as it holds: how many there are, which may be more. None for an entity with no Spline.

**Parameters**

- `entity`
- `into`

**Exceptions**

- `AbyssException`: The id packs no entity.

### Knots

```csharp
public SplineKnot[] Knots(ulong entity)
```

The knots of the Spline on an entity, in its entity's space; none for an entity with no Spline.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: The id packs no entity.
