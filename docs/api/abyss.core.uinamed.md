# UiNamed

Record in `Abyss.Core`, from `Abyss.Core`.

What a selector can name an element by, as bevy\_flair styles it.

```csharp
public record UiNamed
```

## Constructors

### UiNamed

```csharp
public UiNamed(string? Kind, string? Name, IReadOnlyList<string> Classes)
```

What a selector can name an element by, as bevy\_flair styles it.

**Parameters**

- `Kind`: Its kind, `button` or `text`; null for an element of no kind bevy\_flair names.
- `Name`: Its name, which `#` selects; null where it has none.
- `Classes`: Its classes, in the order it has them.

## Properties

### Kind

```csharp
public string? Kind { get; init; }
```

Its kind, `button` or `text`; null for an element of no kind bevy\_flair names.

### Name

```csharp
public string? Name { get; init; }
```

Its name, which `#` selects; null where it has none.

### Classes

```csharp
public IReadOnlyList<string> Classes { get; init; }
```

Its classes, in the order it has them.
