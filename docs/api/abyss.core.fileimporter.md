# FileImporter

Class in `Abyss.Core`, from `Abyss.Core`.

The editor's importer of a kind of file, marked [`ImportsAttribute`](abyss.core.importsattribute.md), with no settings; one with settings is a [`FileImporter<TSettings>`](abyss.core.fileimporter-1.md).

```csharp
public abstract class FileImporter
```

## Methods

### Import

```csharp
public abstract void Import(ImportContext context)
```

Makes what the file `context` is of is to the game: a font with [`ImportContext.AddFont`](abyss.core.importcontext.md#addfont). Run on a thread of its own, never two of one file at once; what it throws is said in the editor's logs and the file's Inspector.

**Parameters**

- `context`
