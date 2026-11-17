# FixedList64

Class in `Abyss.Core`, from `Abyss.Core`.

Makes a [`FixedList64<T>`](abyss.core.fixedlist64-1.md) from a collection expression.

```csharp
public static class FixedList64
```

## Methods

### Create\<T\>

```csharp
public static FixedList64<T> Create<T>(ReadOnlySpan<T> items) where T : unmanaged
```

A list holding `items`.

**Type parameters**

- `T`

**Parameters**

- `items`

**Exceptions**

- `ArgumentException`: There are more than it has room for.
