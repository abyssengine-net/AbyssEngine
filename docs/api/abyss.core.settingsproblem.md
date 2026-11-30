# SettingsProblem

Record in `Abyss.Core`, from `Abyss.Core`.

What is wrong with settings that are a class, and where: a member's path, or empty for the settings as a whole.

```csharp
public record SettingsProblem
```

## Constructors

### SettingsProblem

```csharp
public SettingsProblem(string Path, string Message)
```

What is wrong with settings that are a class, and where: a member's path, or empty for the settings as a whole.

**Parameters**

- `Path`: The member it is of, by names and items' numbers joined by slashes, `Products/2/Id`; empty for none.
- `Message`: What is wrong, said to the person who fixes it.

## Properties

### Path

```csharp
public string Path { get; init; }
```

The member it is of, by names and items' numbers joined by slashes, `Products/2/Id`; empty for none.

### Message

```csharp
public string Message { get; init; }
```

What is wrong, said to the person who fixes it.
