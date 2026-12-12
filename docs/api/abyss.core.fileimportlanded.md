# FileImportLanded

Record in `Abyss.Core`, from `Abyss.Core`.

What an import came to: what it made, what it read beside the file, what it said, or why it failed.

```csharp
public record FileImportLanded
```

## Constructors

### FileImportLanded

```csharp
public FileImportLanded(IReadOnlyList<ImportedOutput> Outputs, IReadOnlyList<string> Reads, IReadOnlyList<string> Warnings, string? Problem)
```

What an import came to: what it made, what it read beside the file, what it said, or why it failed.

**Parameters**

- `Outputs`: What it made, in order.
- `Reads`: The files it read beside the one imported, by their whole paths.
- `Warnings`: What it said of the file, going on.
- `Problem`: Why it made nothing: what the importer threw, or the engine refused; null where it worked.

## Properties

### Outputs

```csharp
public IReadOnlyList<ImportedOutput> Outputs { get; init; }
```

What it made, in order.

### Reads

```csharp
public IReadOnlyList<string> Reads { get; init; }
```

The files it read beside the one imported, by their whole paths.

### Warnings

```csharp
public IReadOnlyList<string> Warnings { get; init; }
```

What it said of the file, going on.

### Problem

```csharp
public string? Problem { get; init; }
```

Why it made nothing: what the importer threw, or the engine refused; null where it worked.

### Prefabs

```csharp
public IReadOnlyDictionary<string, ImportedPrefab> Prefabs { get; init; }
```

The prefabs it made, by their labels, not written yet: each is built in the editor's world, where the game's components are, with [`World.WriteImportedPrefab`](abyss.core.world.md#writeimportedprefab).
