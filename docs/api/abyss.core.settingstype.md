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
- `Name`: The struct's full name, as its component is registered.
- `Fields`: Its fields, as its layout has them.
- `Hints`: What its fields' attributes say of showing them.
- `Start`: The bytes it starts as: its fields' initializers.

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

The struct's full name, as its component is registered.

### Fields

```csharp
public IReadOnlyList<ComponentField> Fields { get; init; }
```

Its fields, as its layout has them.

### Hints

```csharp
public IReadOnlyList<FieldHint> Hints { get; init; }
```

What its fields' attributes say of showing them.

### Start

```csharp
public byte[] Start { get; init; }
```

The bytes it starts as: its fields' initializers.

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
