# FileKindAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Says which files a [`FileRef`](abyss.core.fileref.md) field's slot takes: those ending in [`FileKindAttribute.Extension`](abyss.core.filekindattribute.md#extension), which a package's own kind of file is known by - `.abynav`.

```csharp
public sealed class FileKindAttribute : Attribute
```

## Constructors

### FileKindAttribute

```csharp
public FileKindAttribute(string extension)
```

The slot takes the files ending in `extension`, its dot included.

**Parameters**

- `extension`

## Properties

### Extension

```csharp
public string Extension { get; }
```

The ending of the files the slot takes, its dot included: `.abynav`.
