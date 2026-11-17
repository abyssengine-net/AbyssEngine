# FadeRule

Class in `Abyss.Core`, from `Abyss.Core`.

A fade a layer gives one change of state rather than its own.

```csharp
public sealed class FadeRule
```

## Properties

### From

```csharp
public string? From { get; set; }
```

The state it fades from, or null for any.

### To

```csharp
public string To { get; set; }
```

The state it fades to.

### Seconds

```csharp
public float Seconds { get; set; }
```

How long, in seconds.

### Curve

```csharp
public FadeCurve Curve { get; set; }
```

Along what.

## Methods

### Copy

```csharp
public FadeRule Copy()
```

A copy, for an edit to change without touching this.
