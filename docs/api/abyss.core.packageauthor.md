# PackageAuthor

Record in `Abyss.Core`, from `Abyss.Core`.

Who made a package.

```csharp
public record PackageAuthor
```

## Constructors

### PackageAuthor

```csharp
public PackageAuthor(string Name, string? Url = null, string? Email = null)
```

Who made a package.

**Parameters**

- `Name`: Their name, as a package's page shows it.
- `Url`: Their site, if they gave one.
- `Email`: Where to write to them, if they gave one.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Their name, as a package's page shows it.

### Url

```csharp
public string? Url { get; init; }
```

Their site, if they gave one.

### Email

```csharp
public string? Email { get; init; }
```

Where to write to them, if they gave one.
