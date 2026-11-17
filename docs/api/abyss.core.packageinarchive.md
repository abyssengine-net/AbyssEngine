# PackageInArchive

Record in `Abyss.Core`, from `Abyss.Core`.

What an archive of a package says it is: its manifest, and the hashes of the files it holds.

```csharp
public record PackageInArchive
```

## Constructors

### PackageInArchive

```csharp
public PackageInArchive(PackageManifest Manifest, PackageFiles Files)
```

What an archive of a package says it is: its manifest, and the hashes of the files it holds.

**Parameters**

- `Manifest`: What its manifest says.
- `Files`: What it holds, each file's hash checked.

## Properties

### Manifest

```csharp
public PackageManifest Manifest { get; init; }
```

What its manifest says.

### Files

```csharp
public PackageFiles Files { get; init; }
```

What it holds, each file's hash checked.
