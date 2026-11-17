# UpdateDone

Record in `Abyss.Core`, from `Abyss.Core`.

What changing a package to another version did.

```csharp
public record UpdateDone
```

## Constructors

### UpdateDone

```csharp
public UpdateDone(int Taken, int Kept, int Trashed)
```

What changing a package to another version did.

**Parameters**

- `Taken`: The files of the version written, or taken out where it has none.
- `Kept`: The files the version changes that the person kept as theirs.
- `Trashed`: The person's versions of files taken, put in the trash.

## Properties

### Taken

```csharp
public int Taken { get; init; }
```

The files of the version written, or taken out where it has none.

### Kept

```csharp
public int Kept { get; init; }
```

The files the version changes that the person kept as theirs.

### Trashed

```csharp
public int Trashed { get; init; }
```

The person's versions of files taken, put in the trash.
