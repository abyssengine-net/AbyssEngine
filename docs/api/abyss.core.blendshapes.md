# BlendShapes

Struct in `Abyss.Core`, from `Abyss.Core`.

The blend shapes of the meshes at and under an entity: a model's root, or one of its nodes. A shape's weight is set on every mesh there that has it, and read from the first.

```csharp
public readonly struct BlendShapes
```

## Example

```csharp
BlendShapes face = world.BlendShapes(character);
face[Addresses.Hero.BlendShapes.Smile] = 0.75f;
face[Addresses.Hero.BlendShapes.Blink] = blinking ? 1f : 0f;
```

## Properties

### Entity

```csharp
public ulong Entity { get; }
```

The entity the shapes are at and under.

### Names

```csharp
public IReadOnlyList<string> Names { get; }
```

The names of the shapes of the entity's own mesh, in their order: none where it carries no weights.

## Indexers

### this[]

```csharp
public float this[BlendShapeKey shape] { get; set; }
```

A shape's weight, by the key the build writes of it: looked for at the place the key says, and by its name where the mesh has another shape there, so the key of another model's shape of the same name sets that one, never another shape.

**Parameters**

- `shape`

**Exceptions**

- `ArgumentException`: No mesh at or under the entity has the shape.

### this[]

```csharp
public float this[string name] { get; set; }
```

A shape's weight, by its name: for a model the build writes no keys of, as one a game downloads. A model in the game's assets has a key for each shape, which a build checks.

**Parameters**

- `name`

**Exceptions**

- `ArgumentException`: No mesh at or under the entity has the shape.

## Methods

### FieldOf

```csharp
public static string FieldOf(string shape)
```

The field a clip's curve sets the weight of the shape `shape` by: `BlendShapes.Smile`.

**Parameters**

- `shape`

### ShapeOf

```csharp
public static string? ShapeOf(string field)
```

The shape a clip's curve's field sets the weight of - `Smile` of `BlendShapes.Smile`, dots and all - or null for a field of anything else.

**Parameters**

- `field`

### Has

```csharp
public bool Has(BlendShapeKey shape)
```

Whether a mesh at or under the entity has the shape.

**Parameters**

- `shape`

### Has

```csharp
public bool Has(string name)
```

Whether a mesh at or under the entity has a shape called `name`.

**Parameters**

- `name`

### TrySet

```csharp
public bool TrySet(BlendShapeKey shape, float weight)
```

Sets a shape's weight where a mesh at or under the entity has it, and says whether one has: for a shape some of a game's models have and others do not.

**Parameters**

- `shape`
- `weight`

## Constants

### List

```csharp
public const string List = "BlendShapes"
```

The name the engine knows the list of a node's weights by, and what a clip's curve setting a shape's weight names it after: `BlendShapes.Smile`.
