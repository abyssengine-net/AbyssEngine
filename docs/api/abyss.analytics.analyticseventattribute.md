# AnalyticsEventAttribute

Class in `Abyss.Analytics`, from `Abyss.Analytics`.

Makes a partial struct or class an event the game sends with [`Analytics.Send`](abyss.analytics.analytics.md#sendt). It is named after its type, `LevelComplete` sent as `level_complete`, unless the attribute names it, and carries each of its public fields and properties, named the same way.

```csharp
public sealed class AnalyticsEventAttribute : Attribute
```

## Remarks

A field holds text, a whole number, a number, a bool or an enum, which is sent by its member's name; a nullable one that is null is left out. Anything else fails the build, and so does a name a service would refuse or more than 25 fields (`ABYSS080` to `ABYSS083`).

## Constructors

### AnalyticsEventAttribute

```csharp
public AnalyticsEventAttribute()
```

An event named after its type.

### AnalyticsEventAttribute

```csharp
public AnalyticsEventAttribute(string name)
```

An event named `name`, so renaming the type doesn't rename it in a dashboard.

**Parameters**

- `name`: What it is sent as: lowercase letters, digits and `_`, a letter first, at most 40 long.

## Properties

### Name

```csharp
public string? Name { get; }
```

What it is sent as; null for its type's name.
