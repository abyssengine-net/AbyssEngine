# FixedList128\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

A list of up to 128 `T` a component holds in itself, as plain data: its room fixed, its items as many as it holds. The Inspector shows it as a list with its size; a scene writes its items.

```csharp
public struct FixedList128<T> where T : unmanaged
```

## Remarks

Its room is counted in items: a `FixedList128<Vector2>` holds 128 points. Used as a list is (`Points = [new(0, 0), new(1, 0)]`, `Add`, an index, `foreach`). Past its count it reads as zero, and an item taken out leaves zero behind, so a scene never keeps what it no longer holds.

## Type parameters

- `T`: What it holds: plain data.

## Properties

### Count

```csharp
public readonly int Count { get; }
```

How many it holds.

### IsEmpty

```csharp
public readonly bool IsEmpty { get; }
```

Whether it holds none.

### IsFull

```csharp
public readonly bool IsFull { get; }
```

Whether it has no room for another.

## Indexers

### this[]

```csharp
public ref T this[int index] { get; }
```

The item at `index`, which is one it holds.

**Parameters**

- `index`

**Exceptions**

- `ArgumentOutOfRangeException`: It holds no item there.

## Methods

### AsSpan

```csharp
public Span<T> AsSpan()
```

The items it holds.

### AsReadOnlySpan

```csharp
public readonly ReadOnlySpan<T> AsReadOnlySpan()
```

The items it holds, to read.

### GetEnumerator

```csharp
public Span<T>.Enumerator GetEnumerator()
```

Goes through the items it holds, each by reference.

### Add

```csharp
public void Add(in T item)
```

Puts `item` after the last it holds.

**Parameters**

- `item`

**Exceptions**

- `InvalidOperationException`: It is full.

### TryAdd

```csharp
public bool TryAdd(in T item)
```

Puts `item` after the last it holds, where there is room.

**Parameters**

- `item`

**Returns** Whether there was room.

### Insert

```csharp
public void Insert(int index, in T item)
```

Puts `item` at `index`, those after it moving up one.

**Parameters**

- `index`
- `item`

**Exceptions**

- `ArgumentOutOfRangeException`: The index is past the items it holds.
- `InvalidOperationException`: It is full.

### RemoveAt

```csharp
public void RemoveAt(int index)
```

Takes out the item at `index`, those after it moving down one, and zero left where the last was.

**Parameters**

- `index`

**Exceptions**

- `ArgumentOutOfRangeException`: It holds no item there.

### Clear

```csharp
public void Clear()
```

Takes out every item, zero left where they were.

## Constants

### Capacity

```csharp
public const int Capacity = 128
```

How many it has room for.
