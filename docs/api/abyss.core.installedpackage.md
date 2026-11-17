# InstalledPackage

Record in `Abyss.Core`, from `Abyss.Core`.

A package a game has: its folder, and what its manifest says.

```csharp
public record InstalledPackage
```

## Constructors

### InstalledPackage

```csharp
public InstalledPackage(string Folder, PackageManifest Manifest)
```

A package a game has: its folder, and what its manifest says.

**Parameters**

- `Folder`: Its folder, whole: `packages/acme.physics` in the game's.
- `Manifest`: What it says of itself.

## Properties

### Folder

```csharp
public string Folder { get; init; }
```

Its folder, whole: `packages/acme.physics` in the game's.

### Manifest

```csharp
public PackageManifest Manifest { get; init; }
```

What it says of itself.
