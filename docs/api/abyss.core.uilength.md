# UiLength

Record struct in `Abyss.Core`, from `Abyss.Core`.

A length of the game's interface: a number and the unit it is in, as an element's style sheet writes one - `UiLength.Px(120)`, `UiLength.Percent(50)`. What a tween of a UI element's size or place moves.

```csharp
public readonly record struct UiLength
```

## Constructors

### UiLength

```csharp
public UiLength(float Value, LengthUnit Unit)
```

A length of the game's interface: a number and the unit it is in, as an element's style sheet writes one - `UiLength.Px(120)`, `UiLength.Percent(50)`. What a tween of a UI element's size or place moves.

**Parameters**

- `Value`: The number.
- `Unit`: What it is a number of.

## Properties

### Value

```csharp
public float Value { get; init; }
```

The number.

### Unit

```csharp
public LengthUnit Unit { get; init; }
```

What it is a number of.

## Methods

### Px

```csharp
public static UiLength Px(float value)
```

So many pixels.

**Parameters**

- `value`

### Percent

```csharp
public static UiLength Percent(float value)
```

So many hundredths of what the length is measured against.

**Parameters**

- `value`

### Vw

```csharp
public static UiLength Vw(float value)
```

So many hundredths of the screen's width.

**Parameters**

- `value`

### Vh

```csharp
public static UiLength Vh(float value)
```

So many hundredths of the screen's height.

**Parameters**

- `value`
