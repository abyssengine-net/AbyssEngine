# ImportedOutput

Record in `Abyss.Core`, from `Abyss.Core`.

Something an import made: its label, its kind, and where it is written.

```csharp
public record ImportedOutput
```

## Constructors

### ImportedOutput

```csharp
public ImportedOutput(string Label, ImportedKind Kind, string Artifact)
```

Something an import made: its label, its kind, and where it is written.

**Parameters**

- `Label`: What it is called among what the file makes.
- `Kind`: What it is.
- `Artifact`: Where it is, its whole path.

## Properties

### Label

```csharp
public string Label { get; init; }
```

What it is called among what the file makes.

### Kind

```csharp
public ImportedKind Kind { get; init; }
```

What it is.

### Artifact

```csharp
public string Artifact { get; init; }
```

Where it is, its whole path.
