# UiTyping

Struct in `Abyss.Core`, from `Abyss.Core`.

The text or number field being typed into, as [`GameUi.Typing`](abyss.core.gameui.md#typing) gives it: what a keyboard the engine does not show itself needs, such as Steam's floating one on a Steam Deck or the game's own drawn for a gamepad.

```csharp
public readonly struct UiTyping
```

## Properties

### Element

```csharp
public UiElement Element { get; }
```

The field.

### Keys

```csharp
public UiKeys Keys { get; }
```

The keys it takes.

### Asked

```csharp
public int Asked { get; }
```

A number that changes each time a keyboard is asked for: as focus comes to a field, and as the field that has it is pressed again, as a player whose keyboard closed asks for it back. A keyboard is shown where it differs from the one it was last shown for.

### X

```csharp
public float X { get; }
```

Its left edge, in pixels from the left of the game's picture - the window in a built game - its physical pixels, not its documents' units; 0, as the rest, for a field on a UI panel in the world.

### Y

```csharp
public float Y { get; }
```

Its top edge, in pixels from the top of the game's picture, as [`UiTyping.X`](abyss.core.uityping.md#x) is.

### Width

```csharp
public float Width { get; }
```

How wide it is, in pixels, as [`UiTyping.X`](abyss.core.uityping.md#x) is.

### Height

```csharp
public float Height { get; }
```

How tall it is, in pixels, as [`UiTyping.X`](abyss.core.uityping.md#x) is.
