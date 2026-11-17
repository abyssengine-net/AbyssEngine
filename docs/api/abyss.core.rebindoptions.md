# RebindOptions

Record in `Abyss.Core`, from `Abyss.Core`.

What [`GameCode.Rebind`](abyss.core.gamecode.md#rebind) listens for.

```csharp
public record RebindOptions
```

## Properties

### Default

```csharp
public static RebindOptions Default { get; }
```

Escape or Start cancels, the binding's own device alone is heard, and every mouse button.

### Cancel

```csharp
public IReadOnlyList<BindingSource> Cancel { get; init; }
```

What cancels it, leaving the binding as it was: Escape and a gamepad's Start.

### AnyDevice

```csharp
public bool AnyDevice { get; init; }
```

Whether whatever device is used is bound: false hears the device the binding reads now alone — the keyboard and mouse for a key, a gamepad for a button — so a menu with a column for each keeps them apart.

### Mouse

```csharp
public MouseButtons Mouse { get; init; }
```

The mouse buttons heard; a game whose menu is clicked through may leave the left one out.
