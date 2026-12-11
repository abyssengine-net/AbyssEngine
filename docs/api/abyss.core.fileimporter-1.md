# FileImporter\<TSettings\>

Class in `Abyss.Core`, from `Abyss.Core`.

The editor's importer of a kind of file, marked [`ImportsAttribute`](abyss.core.importsattribute.md), with settings of its own for each file - `TSettings`, marked [`ImportSettingsAttribute`](abyss.core.importsettingsattribute.md) - kept in the file's sidecar and shown in its Inspector.

```csharp
public abstract class FileImporter<TSettings> : FileImporter where TSettings : unmanaged
```

## Type parameters

- `TSettings`: Its settings.

## Methods

### Import

```csharp
public override sealed void Import(ImportContext context)
```

Imports with the settings as they start, their fields' initializers.

**Parameters**

- `context`

### Import

```csharp
public abstract void Import(ImportContext context, in TSettings settings)
```

Makes what the file `context` is of is to the game, as `settings` say: a font with [`ImportContext.AddFont`](abyss.core.importcontext.md#addfont). Run on a thread of its own, never two of one file at once; what it throws is said in the editor's logs and the file's Inspector.

**Parameters**

- `context`
- `settings`

### DrawSettings

```csharp
public virtual bool DrawSettings(EditorUi ui, ref TSettings settings)
```

Draws a file's settings in its Inspector, Apply importing the file again as they say: each field a row, as a component's, unless an importer draws them its own way with `ui`.

**Parameters**

- `ui`
- `settings`

**Returns** Whether they were changed this frame.
