# AssetSetup

Record in `Abyss.Core`, from `Abyss.Core`.

Where a world's assets are read from.

```csharp
public record AssetSetup
```

## Constructors

### AssetSetup

```csharp
public AssetSetup(string? Root = null)
```

Where a world's assets are read from.

**Parameters**

- `Root`: The directory every loaded path is resolved against, or `null` for Bevy's default, `assets` beside the executable. The only boundary between a path and the disk, so a host that lets a person or a script name files sets it to the project.

## Properties

### Root

```csharp
public string? Root { get; init; }
```

The directory every loaded path is resolved against, or `null` for Bevy's default, `assets` beside the executable. The only boundary between a path and the disk, so a host that lets a person or a script name files sets it to the project.
