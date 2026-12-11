# ImportsAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a class as the editor's importer of the files whose extension is [`ImportsAttribute.Extension`](abyss.core.importsattribute.md#extension): a [`FileImporter`](abyss.core.fileimporter.md) or [`FileImporter<TSettings>`](abyss.core.fileimporter-1.md) in a game's or a package's code, which the editor runs as such a file is added or changed, or its settings are, and whose [`ImportContext`](abyss.core.importcontext.md) makes what the file is to the game.

```csharp
public sealed class ImportsAttribute : Attribute
```

## Remarks

The editor's alone: a built game never makes one, and reads what its imports made.

## Constructors

### ImportsAttribute

```csharp
public ImportsAttribute(string extension)
```

An importer of the files whose extension is `extension`.

**Parameters**

- `extension`: The extension, with its dot: `.fnt`.

## Properties

### Extension

```csharp
public string Extension { get; }
```

The extension of the files it imports, with its dot: `.fnt`.

### Version

```csharp
public int Version { get; set; }
```

What it imports as: raising it imports every such file again, as a fix to the importer should.

### Title

```csharp
public string? Title { get; set; }
```

What the Inspector calls it; its class's name in words where none is given.
