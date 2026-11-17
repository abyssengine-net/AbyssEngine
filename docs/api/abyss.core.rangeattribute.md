# RangeAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Shows a number field as a slider between two values, and keeps what is typed into it between them.

```csharp
public sealed class RangeAttribute : Attribute
```

## Remarks

**It bounds the Inspector, not the field:** a system can write any value, and only what is dragged or typed is held inside the range.

For a number only; elsewhere the generator warns and it does nothing. On a whole-number field the slider moves between the whole numbers inside the range.

```csharp
[AbyssComponent]
public partial struct Spin
{
    [Range(0f, 10f)]
    public float Speed;
}
```

## Constructors

### RangeAttribute

```csharp
public RangeAttribute(double min, double max)
```

Shows a number field as a slider between two values, and keeps what is typed into it between them.

**Parameters**

- `min`: The smallest value the slider reaches.
- `max`: The largest value the slider reaches.

**It bounds the Inspector, not the field:** a system can write any value, and only what is dragged or typed is held inside the range.

For a number only; elsewhere the generator warns and it does nothing. On a whole-number field the slider moves between the whole numbers inside the range.

```csharp
[AbyssComponent]
public partial struct Spin
{
    [Range(0f, 10f)]
    public float Speed;
}
```

## Properties

### Min

```csharp
public double Min { get; }
```

The smallest value the slider reaches.

### Max

```csharp
public double Max { get; }
```

The largest value the slider reaches.
