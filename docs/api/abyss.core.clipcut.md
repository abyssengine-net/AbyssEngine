# ClipCut

Record in `Abyss.Core`, from `Abyss.Core`.

A clip cut from one of a model's takes - the animations its file holds - by its name, the take, and where in the take it starts and ends.

```csharp
public record ClipCut
```

## Constructors

### ClipCut

```csharp
public ClipCut(string Name, string Take, float? From, float? To)
```

A clip cut from one of a model's takes - the animations its file holds - by its name, the take, and where in the take it starts and ends.

**Parameters**

- `Name`: What the clip is called: what code and a controller's state name it by.
- `Take`: The take it is cut from, by the name the file gives it.
- `From`: Where in the take it starts, in seconds; null for the take's start.
- `To`: Where in the take it ends, in seconds; null for the take's end.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What the clip is called: what code and a controller's state name it by.

### Take

```csharp
public string Take { get; init; }
```

The take it is cut from, by the name the file gives it.

### From

```csharp
public float? From { get; init; }
```

Where in the take it starts, in seconds; null for the take's start.

### To

```csharp
public float? To { get; init; }
```

Where in the take it ends, in seconds; null for the take's end.
