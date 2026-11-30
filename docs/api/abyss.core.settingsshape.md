# SettingsShape

Record in `Abyss.Core`, from `Abyss.Core`.

A class's members, as settings that are a class keep them: what the source generator describes of a class marked [`ProjectSettingsAttribute`](abyss.core.projectsettingsattribute.md), and of each class it holds.

```csharp
public record SettingsShape
```

## Constructors

### SettingsShape

```csharp
public SettingsShape(string Name, IReadOnlyList<SettingsMember> Members)
```

A class's members, as settings that are a class keep them: what the source generator describes of a class marked [`ProjectSettingsAttribute`](abyss.core.projectsettingsattribute.md), and of each class it holds.

**Parameters**

- `Name`: The class's full name.
- `Members`: Its members, in the order it declares them.

## Properties

### Name

```csharp
public string Name { get; init; }
```

The class's full name.

### Members

```csharp
public IReadOnlyList<SettingsMember> Members { get; init; }
```

Its members, in the order it declares them.

### Start

```csharp
public string Start { get; init; }
```

A new one's members as its file keeps them, its initializers written out: what a member a file does not name is, and an item added to a list.
