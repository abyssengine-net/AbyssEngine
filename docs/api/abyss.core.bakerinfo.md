# BakerInfo

Record in `Abyss.Core`, from `Abyss.Core`.

A baker, as the editor knows it; see [`Schedule.BakeInEditor`](abyss.core.schedule.md#bakeineditor).

```csharp
public record BakerInfo
```

## Constructors

### BakerInfo

```csharp
public BakerInfo(string Name, string Title, string Version)
```

A baker, as the editor knows it; see [`Schedule.BakeInEditor`](abyss.core.schedule.md#bakeineditor).

**Parameters**

- `Name`: Its name, what a model's sidecar ticks it by: `abyss.physics3d`.
- `Title`: What its tick is called in a model's import settings: `Physics 3D`.
- `Version`: What it bakes as: a change bakes every model ticked for it again.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its name, what a model's sidecar ticks it by: `abyss.physics3d`.

### Title

```csharp
public string Title { get; init; }
```

What its tick is called in a model's import settings: `Physics 3D`.

### Version

```csharp
public string Version { get; init; }
```

What it bakes as: a change bakes every model ticked for it again.
