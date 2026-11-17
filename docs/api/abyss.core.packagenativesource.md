# PackageNativeSource

Record in `Abyss.Core`, from `Abyss.Core`.

What a package's native libraries are built from, as the notices beside a built game name it.

```csharp
public record PackageNativeSource
```

## Constructors

### PackageNativeSource

```csharp
public PackageNativeSource(string Name, string Version, string License, string? Url, string? LicenseFile)
```

What a package's native libraries are built from, as the notices beside a built game name it.

**Parameters**

- `Name`: What it is called: `Box2D`.
- `Version`: The version built: `3.1.1`.
- `License`: Its license, as an SPDX expression: `MIT`.
- `Url`: Where it comes from, or null.
- `LicenseFile`: Its license's text, a file in the package's native folder by its path in the package, or null for the license's standard text.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What it is called: `Box2D`.

### Version

```csharp
public string Version { get; init; }
```

The version built: `3.1.1`.

### License

```csharp
public string License { get; init; }
```

Its license, as an SPDX expression: `MIT`.

### Url

```csharp
public string? Url { get; init; }
```

Where it comes from, or null.

### LicenseFile

```csharp
public string? LicenseFile { get; init; }
```

Its license's text, a file in the package's native folder by its path in the package, or null for the license's standard text.
