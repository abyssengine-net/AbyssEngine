# FileImportJob

Record in `Abyss.Core`, from `Abyss.Core`.

What the editor asks of an import: the file, its settings, and where what it makes goes.

```csharp
public record FileImportJob
```

## Constructors

### FileImportJob

```csharp
public FileImportJob(string Importer, string Path, string FullPath, byte[] Settings, string Artifacts, string Stem)
```

What the editor asks of an import: the file, its settings, and where what it makes goes.

**Parameters**

- `Importer`: The importer, by its [`ImporterInfo.Name`](abyss.core.importerinfo.md#name).
- `Path`: The file's path, as the project names its assets.
- `FullPath`: The file's whole path on the disk.
- `Settings`: The bytes of its settings, as long as their struct; empty for an importer with none.
- `Artifacts`: Where what it makes is written: each as `stem.label` and its kind's extension there.
- `Stem`: What what it makes is named after: its identity.

## Properties

### Importer

```csharp
public string Importer { get; init; }
```

The importer, by its [`ImporterInfo.Name`](abyss.core.importerinfo.md#name).

### Path

```csharp
public string Path { get; init; }
```

The file's path, as the project names its assets.

### FullPath

```csharp
public string FullPath { get; init; }
```

The file's whole path on the disk.

### Settings

```csharp
public byte[] Settings { get; init; }
```

The bytes of its settings, as long as their struct; empty for an importer with none.

### Artifacts

```csharp
public string Artifacts { get; init; }
```

Where what it makes is written: each as `stem.label` and its kind's extension there.

### Stem

```csharp
public string Stem { get; init; }
```

What what it makes is named after: its identity.
