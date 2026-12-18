# IAnalyticsEvent

Interface in `Abyss.Analytics`, from `Abyss.Analytics`.

An event the game sends: what the build makes a type marked [`AnalyticsEventAttribute`](abyss.analytics.analyticseventattribute.md). Not written by hand.

```csharp
public interface IAnalyticsEvent
```

## Properties

### EventName

```csharp
string EventName { get; }
```

What it is sent as: `level_complete`.

## Methods

### WriteFields

```csharp
void WriteFields(AnalyticsFields fields)
```

Adds each of its fields to `fields`, in the order they are written.

**Parameters**

- `fields`: What it is sent with.
