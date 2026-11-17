# RegisteredVersion

Record in `Abyss.Core`, from `Abyss.Core`.

A version of a package the registry has: its archive, and what its manifest says.

```csharp
public record RegisteredVersion
```

## Constructors

### RegisteredVersion

```csharp
public RegisteredVersion(string Version, string Archive, PackageManifest Manifest)
```

A version of a package the registry has: its archive, and what its manifest says.

**Parameters**

- `Version`: Its version.
- `Archive`: Its archive, whole.
- `Manifest`: What it says of itself.

## Properties

### Version

```csharp
public string Version { get; init; }
```

Its version.

### Archive

```csharp
public string Archive { get; init; }
```

Its archive, whole.

### Manifest

```csharp
public PackageManifest Manifest { get; init; }
```

What it says of itself.
