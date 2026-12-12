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

## Methods

### ExtensionOf

```csharp
public static string ExtensionOf(ImportedKind kind)
```

What a thing of `kind` an import made is kept as, with its dot: `.ttf`, `.ktx2`, `.asset`, `.abymesh`, `.mat`, `.anim`, `.prefab`, and `.sound` for a sound in whichever format it is kept, which is read by what it holds.

**Parameters**

- `kind`

### FolderOf

```csharp
public static string FolderOf(string cache, AssetGuid id)
```

The folder a file's imports are written to in the cache folder `cache`, its whole path.

**Parameters**

- `cache`
- `id`

### ArtifactOf

```csharp
public static string ArtifactOf(string cache, AssetGuid id, string label, ImportedKind kind)
```

Where what a file's import made under `label` is in the cache folder `cache`, its whole path, whether or not it is there.

**Parameters**

- `cache`
- `id`
- `label`
- `kind`

## Constants

### SourceExtension

```csharp
public const string SourceExtension = ".png"
```

What an image an import made is kept as before it is imported: a PNG, `stem.label.png`.

### InfoExtension

```csharp
public const string InfoExtension = ".image.json"
```

What is kept beside an image an import made: its [`ImportedImageInfo`](abyss.core.importedimageinfo.md), `stem.label.image.json`.

### SoundInfoExtension

```csharp
public const string SoundInfoExtension = ".sound.json"
```

What is kept beside a sound an import made: its [`ImportedSoundInfo`](abyss.core.importedsoundinfo.md), `stem.label.sound.json`.

### MeshInfoExtension

```csharp
public const string MeshInfoExtension = ".mesh.json"
```

What is kept beside a mesh an import made: its [`ImportedMeshInfo`](abyss.core.importedmeshinfo.md), `stem.label.mesh.json`.

### Folder

```csharp
public const string Folder = "imports"
```

The folder of the imports, in a project's cache folder.
