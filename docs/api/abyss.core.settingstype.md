# SettingsType

Record in `Abyss.Core`, from `Abyss.Core`.

A project's settings declared in code, described for an editor to show and a file to keep. See [`World.SettingsTypes`](abyss.core.world.md#settingstypes).

```csharp
public record SettingsType
```

## Constructors

### SettingsType

```csharp
public SettingsType(string Title, string File, string Name, IReadOnlyList<ComponentField> Fields, IReadOnlyList<FieldHint> Hints, byte[] Start)
```

A project's settings declared in code, described for an editor to show and a file to keep. See [`World.SettingsTypes`](abyss.core.world.md#settingstypes).

**Parameters**

- `Title`: Its page's name in Project Settings.
- `File`: Its file under `settings`, without `.json`.
- `Name`: The struct's or class's full name; a struct's component is registered by it.
- `Fields`: A struct's fields, as its layout has them; empty for a class.
- `Hints`: What a struct's fields' attributes say of showing them; empty for a class.
- `Start`: The bytes a struct starts as, its fields' initializers; empty for a class.

## Properties

### Title

```csharp
public string Title { get; init; }
```

Its page's name in Project Settings.

### File

```csharp
public string File { get; init; }
```

Its file under `settings`, without `.json`.

### Name

```csharp
public string Name { get; init; }
```

The struct's or class's full name; a struct's component is registered by it.

### Fields

```csharp
public IReadOnlyList<ComponentField> Fields { get; init; }
```

A struct's fields, as its layout has them; empty for a class.

### Hints

```csharp
public IReadOnlyList<FieldHint> Hints { get; init; }
```

What a struct's fields' attributes say of showing them; empty for a class.

### Start

```csharp
public byte[] Start { get; init; }
```

The bytes a struct starts as, its fields' initializers; empty for a class.

### Shape

```csharp
public SettingsShape? Shape { get; init; }
```

A class's members, what it starts as among them; null for a struct.

### Parent

```csharp
public string? Parent { get; init; }
```

The file of the settings whose page theirs is under, without `.json`; null for a page of its own.

### PathName

```csharp
public string PathName { get; }
```

Where a game keeps them, and its pack: `settings/physics-2d.json`.

## Methods

### FileIn

```csharp
public string FileIn(string game)
```

Where the game at `game` keeps them.

**Parameters**

- `game`
