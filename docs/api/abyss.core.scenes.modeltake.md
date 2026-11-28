# ModelTake

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One of a model's takes - the animations its file holds - which its clips are cut from.

```csharp
public record ModelTake
```

## Constructors

### ModelTake

```csharp
public ModelTake(string Name, float Duration, float Rate)
```

One of a model's takes - the animations its file holds - which its clips are cut from.

**Parameters**

- `Name`: What the file calls it, or `Animation0`.
- `Duration`: How long it is, in seconds.
- `Rate`: How many frames a second it was made at, as the file says, or as its keys are spaced.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What the file calls it, or `Animation0`.

### Duration

```csharp
public float Duration { get; init; }
```

How long it is, in seconds.

### Rate

```csharp
public float Rate { get; init; }
```

How many frames a second it was made at, as the file says, or as its keys are spaced.
