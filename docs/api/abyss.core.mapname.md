# MapName

Record struct in `Abyss.Core`, from `Abyss.Core`.

An input map as code names it: `Actions.Maps.UI`, which the build writes; its name; or the [`InputMap`](abyss.core.inputmap.md) itself. Found by its identity first, as [`ActionName`](abyss.core.actionname.md) is.

```csharp
public readonly record struct MapName
```

## Constructors

### MapName

```csharp
public MapName(string Name, ulong Id = 0)
```

An input map as code names it: `Actions.Maps.UI`, which the build writes; its name; or the [`InputMap`](abyss.core.inputmap.md) itself. Found by its identity first, as [`ActionName`](abyss.core.actionname.md) is.

**Parameters**

- `Name`: Its name.
- `Id`: Its identity, or zero to find it by its name alone.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its name.

### Id

```csharp
public ulong Id { get; init; }
```

Its identity, or zero to find it by its name alone.

## Methods

### ToString

```csharp
public override string ToString()
```

## Operators

### implicit operator MapName

```csharp
public static implicit operator MapName(string name)
```

The map called `name`.

**Parameters**

- `name`

### implicit operator MapName

```csharp
public static implicit operator MapName(InputMap map)
```

The map itself.

**Parameters**

- `map`
