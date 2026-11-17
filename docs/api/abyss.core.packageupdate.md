# PackageUpdate

Record in `Abyss.Core`, from `Abyss.Core`.

What changing a game's copy of a package to another version the registry has would do: each file it would change, what the copy has done to it, the files of the person's it leaves alone, and why it cannot be done or what it would break.

```csharp
public record PackageUpdate
```

## Constructors

### PackageUpdate

```csharp
public PackageUpdate(string Id, string From, string To, IReadOnlyList<UpdateFile> Files, IReadOnlyList<string> Kept, IReadOnlyList<string> Problems, IReadOnlyList<string> Warnings)
```

What changing a game's copy of a package to another version the registry has would do: each file it would change, what the copy has done to it, the files of the person's it leaves alone, and why it cannot be done or what it would break.

**Parameters**

- `Id`: The package.
- `From`: The version the game has.
- `To`: The version it would have.
- `Files`: Each file the version changes, by path.
- `Kept`: Each file the person changed and the version did not, kept as it is.
- `Problems`: Why it cannot be done: a package the version needs that the game has not at a version it takes.
- `Warnings`: What it would break: a package needing this one at versions the new one is not, an engine it is not made for.

## Properties

### Id

```csharp
public string Id { get; init; }
```

The package.

### From

```csharp
public string From { get; init; }
```

The version the game has.

### To

```csharp
public string To { get; init; }
```

The version it would have.

### Files

```csharp
public IReadOnlyList<UpdateFile> Files { get; init; }
```

Each file the version changes, by path.

### Kept

```csharp
public IReadOnlyList<string> Kept { get; init; }
```

Each file the person changed and the version did not, kept as it is.

### Problems

```csharp
public IReadOnlyList<string> Problems { get; init; }
```

Why it cannot be done: a package the version needs that the game has not at a version it takes.

### Warnings

```csharp
public IReadOnlyList<string> Warnings { get; init; }
```

What it would break: a package needing this one at versions the new one is not, an engine it is not made for.
