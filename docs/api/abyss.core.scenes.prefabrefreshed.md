# PrefabRefreshed

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

What bringing a scene's instances up to date with their prefabs did.

```csharp
public record PrefabRefreshed
```

## Constructors

### PrefabRefreshed

```csharp
public PrefabRefreshed(int Instances, IReadOnlyList<(ulong Was, ulong Is)> Remade, IReadOnlyList<string> Notes)
```

What bringing a scene's instances up to date with their prefabs did.

**Parameters**

- `Instances`: How many instances were built again.
- `Remade`: Each entity of them that is still there, as the entity it was and the one it is now.
- `Notes`: What could not be carried over, in words.

## Properties

### Instances

```csharp
public int Instances { get; init; }
```

How many instances were built again.

### Remade

```csharp
public IReadOnlyList<(ulong Was, ulong Is)> Remade { get; init; }
```

Each entity of them that is still there, as the entity it was and the one it is now.

### Notes

```csharp
public IReadOnlyList<string> Notes { get; init; }
```

What could not be carried over, in words.
