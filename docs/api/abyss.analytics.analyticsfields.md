# AnalyticsFields

Class in `Abyss.Analytics`, from `Abyss.Analytics`.

The fields an event is sent with, in the order it wrote them; a value that is null, or a number that is no number, left out.

```csharp
public sealed class AnalyticsFields : IReadOnlyList<AnalyticsField>
```

## Properties

### Count

```csharp
public int Count { get; }
```

## Indexers

### this[]

```csharp
public AnalyticsField this[int index] { get; }
```

**Parameters**

- `index`

## Methods

### Add

```csharp
public void Add(string name, string? value)
```

Adds a field of text.

**Parameters**

- `name`: The field's name.
- `value`: Its value; null for none.

### Add

```csharp
public void Add(string name, long? value)
```

Adds a field of a whole number.

**Parameters**

- `name`: The field's name.
- `value`: Its value; null for none.

### Add

```csharp
public void Add(string name, double? value)
```

Adds a field of a number; one that is infinite or not a number is left out, as no service can be sent it.

**Parameters**

- `name`: The field's name.
- `value`: Its value; null for none.

### Add

```csharp
public void Add(string name, bool? value)
```

Adds a field of a bool.

**Parameters**

- `name`: The field's name.
- `value`: Its value; null for none.

### GetEnumerator

```csharp
public IEnumerator<AnalyticsField> GetEnumerator()
```
