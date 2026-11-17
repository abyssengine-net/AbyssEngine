# ReadOnlyDynamicList\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

One entity's list, to read: a view, as [`DynamicList<T>`](abyss.core.dynamiclist-1.md) is.

```csharp
public readonly ref struct ReadOnlyDynamicList<T> where T : unmanaged
```

## Type parameters

- `T`: The plain-data struct one item is.

## Properties

### Count

```csharp
public int Count { get; }
```

How many items it holds.

## Indexers

### this[]

```csharp
public ref readonly T this[int index] { get; }
```

The item at `index`.

**Parameters**

- `index`

**Exceptions**

- `ArgumentOutOfRangeException`: No item is there.

## Methods

### AsSpan

```csharp
public ReadOnlySpan<T> AsSpan()
```

The items it holds, as a span.

### ToArray

```csharp
public T[] ToArray()
```

A copy of the items it holds.

### GetEnumerator

```csharp
public ReadOnlySpan<T>.Enumerator GetEnumerator()
```

Walks the items in order.
