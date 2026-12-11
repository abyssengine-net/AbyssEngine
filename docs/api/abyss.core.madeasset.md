# MadeAsset

Record in `Abyss.Core`, from `Abyss.Core`.

Something an import made, as the file's sidecar keeps it: its label, its kind, and an image's slices by their names, in order - what its keys are made of where the file is addressable.

```csharp
public record MadeAsset
```

## Constructors

### MadeAsset

```csharp
public MadeAsset(string Label, ImportedKind Kind, IReadOnlyList<string> Slices)
```

Something an import made, as the file's sidecar keeps it: its label, its kind, and an image's slices by their names, in order - what its keys are made of where the file is addressable.

**Parameters**

- `Label`: What it is called among what the file makes.
- `Kind`: What it is.
- `Slices`: An image's slices' names, in order; empty for none, and for anything but an image.

### MadeAsset

```csharp
public MadeAsset(string label, ImportedKind kind)
```

Something of no slices.

**Parameters**

- `label`
- `kind`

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

### Slices

```csharp
public IReadOnlyList<string> Slices { get; init; }
```

An image's slices' names, in order; empty for none, and for anything but an image.

## Methods

### Equals

```csharp
public bool Equals(MadeAsset? other)
```

**Parameters**

- `other`

### GetHashCode

```csharp
public override int GetHashCode()
```
