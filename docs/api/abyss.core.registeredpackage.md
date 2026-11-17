# RegisteredPackage

Record in `Abyss.Core`, from `Abyss.Core`.

A package the registry has, every version of it, oldest first.

```csharp
public record RegisteredPackage
```

## Constructors

### RegisteredPackage

```csharp
public RegisteredPackage(string Id, IReadOnlyList<RegisteredVersion> Versions)
```

A package the registry has, every version of it, oldest first.

**Parameters**

- `Id`: Its id.
- `Versions`: Each version kept, oldest first.

## Properties

### Id

```csharp
public string Id { get; init; }
```

Its id.

### Versions

```csharp
public IReadOnlyList<RegisteredVersion> Versions { get; init; }
```

Each version kept, oldest first.

### Newest

```csharp
public RegisteredVersion Newest { get; }
```

Its newest version.
