# FileDrop

Record struct in `Abyss.Core`, from `Abyss.Core`.

A file dragged over a window or dropped on it, as [`World.ReadFileDrops`](abyss.core.world.md#readfiledrops) reports it.

```csharp
public readonly record struct FileDrop
```

## Constructors

### FileDrop

```csharp
public FileDrop(FileDropKind Kind, string Path)
```

A file dragged over a window or dropped on it, as [`World.ReadFileDrops`](abyss.core.world.md#readfiledrops) reports it.

**Parameters**

- `Kind`: What it is doing.
- `Path`: Where it is, as the platform named it: absolute, with the platform's separators. Empty for a [`FileDropKind.Canceled`](abyss.core.filedropkind.md), which names no file.

## Properties

### Kind

```csharp
public FileDropKind Kind { get; init; }
```

What it is doing.

### Path

```csharp
public string Path { get; init; }
```

Where it is, as the platform named it: absolute, with the platform's separators. Empty for a [`FileDropKind.Canceled`](abyss.core.filedropkind.md), which names no file.
