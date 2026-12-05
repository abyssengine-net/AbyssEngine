# ListedPackage

Record in `Abyss.Core`, from `Abyss.Core`.

One package a game's list names: its id, the version the game has, where it came from, and the builds it goes into.

```csharp
public record ListedPackage
```

## Constructors

### ListedPackage

```csharp
public ListedPackage(string Id, string Version, PackageSource From)
```

One package a game's list names: its id, the version the game has, where it came from, and the builds it goes into.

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

### Profiles

```csharp
public IReadOnlyList<string>? Profiles { get; init; }
```

The ids of the Build Profiles whose builds it goes into, of those of the platforms it is for; null for every one, those made later among them, which a package is in until the game says otherwise.

## Methods

### IsIn

```csharp
public bool IsIn(string profile)
```

Whether a build of the profile `profile` takes it, as far as the list says.

**Parameters**

- `profile`
