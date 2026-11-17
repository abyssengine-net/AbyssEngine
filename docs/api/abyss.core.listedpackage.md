# ListedPackage

Record in `Abyss.Core`, from `Abyss.Core`.

One package a game's list names: its id, the version the game has, and where it came from.

```csharp
public record ListedPackage
```

## Constructors

### ListedPackage

```csharp
public ListedPackage(string Id, string Version, PackageSource From)
```

One package a game's list names: its id, the version the game has, and where it came from.

**Parameters**

- `Id`: The package's id: `abyss.physics3d`.
- `Version`: The version the game has: `0.9.0`.
- `From`: Where it came from.

## Properties

### Id

```csharp
public string Id { get; init; }
```

The package's id: `abyss.physics3d`.

### Version

```csharp
public string Version { get; init; }
```

The version the game has: `0.9.0`.

### From

```csharp
public PackageSource From { get; init; }
```

Where it came from.
