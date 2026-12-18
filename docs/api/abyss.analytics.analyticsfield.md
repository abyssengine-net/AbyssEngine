# AnalyticsField

Record struct in `Abyss.Analytics`, from `Abyss.Analytics`.

One field of an event, as the services are sent it: its name, and its value, which is a `string`, a `long`, a `double` or a `bool`.

```csharp
public readonly record struct AnalyticsField
```

## Constructors

### AnalyticsField

```csharp
public AnalyticsField(string Name, object Value)
```

One field of an event, as the services are sent it: its name, and its value, which is a `string`, a `long`, a `double` or a `bool`.

**Parameters**

- `Name`: Its name: `level`.
- `Value`: Its value: text, a whole number, a number or a bool.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its name: `level`.

### Value

```csharp
public object Value { get; init; }
```

Its value: text, a whole number, a number or a bool.

## Methods

### ToString

```csharp
public override string ToString()
```

The field as the editor's Console shows it: `level=3`, text in quotes.
