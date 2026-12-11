# ImporterInfo

Record in `Abyss.Core`, from `Abyss.Core`.

A package's or a game's importer of a kind of file, as the editor knows it.

```csharp
public record ImporterInfo
```

## Constructors

### ImporterInfo

```csharp
public ImporterInfo(string Name, string Extension, int Version, string Title, string Assembly, SettingsType? Settings)
```

A package's or a game's importer of a kind of file, as the editor knows it.

**Parameters**

- `Name`: The importer's class, its full name: what it is known by.
- `Extension`: The extension of the files it imports, lowercase, with its dot: `.fnt`.
- `Version`: What it imports as; a change imports every such file again.
- `Title`: What the Inspector calls it.
- `Assembly`: The assembly it is in, by its name: the game's, or a package's.
- `Settings`: Its settings' struct, described; null for an importer with none.

## Properties

### Name

```csharp
public string Name { get; init; }
```

The importer's class, its full name: what it is known by.

### Extension

```csharp
public string Extension { get; init; }
```

The extension of the files it imports, lowercase, with its dot: `.fnt`.

### Version

```csharp
public int Version { get; init; }
```

What it imports as; a change imports every such file again.

### Title

```csharp
public string Title { get; init; }
```

What the Inspector calls it.

### Assembly

```csharp
public string Assembly { get; init; }
```

The assembly it is in, by its name: the game's, or a package's.

### Settings

```csharp
public SettingsType? Settings { get; init; }
```

Its settings' struct, described; null for an importer with none.
