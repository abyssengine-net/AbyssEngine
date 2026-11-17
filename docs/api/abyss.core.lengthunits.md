# LengthUnits

Class in `Abyss.Core`, from `Abyss.Core`.

Names a [`LengthUnit`](abyss.core.lengthunit.md) as a clip file writes it.

```csharp
public static class LengthUnits
```

## Methods

### NameOf

```csharp
public static string NameOf(LengthUnit unit)
```

As a file writes it: `px`, `%`, `vw`, `vh`, `vmin`, `vmax`, `em` or `rem`.

**Parameters**

- `unit`

### Named

```csharp
public static LengthUnit? Named(string name)
```

The unit a file names; null for what names none.

**Parameters**

- `name`
