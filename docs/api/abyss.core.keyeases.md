# KeyEases

Class in `Abyss.Core`, from `Abyss.Core`.

Names a [`KeyEase`](abyss.core.keyease.md) as a clip file writes it after a key's time and value.

```csharp
public static class KeyEases
```

## Methods

### NameOf

```csharp
public static string? NameOf(KeyEase ease)
```

As a file writes it: `smooth`, `linear` or `constant`; null for [`KeyEase.Curve`](abyss.core.keyease.md), which a file writes nothing for.

**Parameters**

- `ease`

### Named

```csharp
public static KeyEase? Named(string name)
```

The ease a file names; null for what names none.

**Parameters**

- `name`
