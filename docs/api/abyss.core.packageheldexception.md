# PackageHeldException

Class in `Abyss.Core`, from `Abyss.Core`.

A file or folder of a package that would not be let go of - another program has it open - so the package was not removed: it is as it was.

```csharp
public sealed class PackageHeldException : IOException
```

## Constructors

### PackageHeldException

```csharp
public PackageHeldException(string path, Exception reason)
```

What would not be let go of, and why, as the platform said.

**Parameters**

- `path`
- `reason`

## Properties

### Path

```csharp
public string Path { get; }
```

The file or folder, whole.
