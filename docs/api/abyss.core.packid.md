# PackId

Record struct in `Abyss.Core`, from `Abyss.Core`.

A pack a game attached with [`PackAccess.Attach`](abyss.core.packaccess.md#attach), by its whole path: what takes it away again.

```csharp
public readonly record struct PackId
```

## Constructors

### PackId

```csharp
public PackId(string Path)
```

A pack a game attached with [`PackAccess.Attach`](abyss.core.packaccess.md#attach), by its whole path: what takes it away again.

**Parameters**

- `Path`: The pack, its whole path.

## Properties

### Path

```csharp
public string Path { get; init; }
```

The pack, its whole path.
