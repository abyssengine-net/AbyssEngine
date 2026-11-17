# ResourceBorrow\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

An exclusive borrow of a resource, held for as long as the borrow is alive.

```csharp
public readonly ref struct ResourceBorrow<T> where T : unmanaged
```

## Remarks

As [`ChunkCollection`](abyss.core.chunkcollection.md): a `ref struct` whose [`ResourceBorrow<T>.Dispose`](abyss.core.resourceborrow-1.md#dispose) gives the borrow back, used with `using`, which the compiler keeps out of fields and closures.

Always exclusive, as this path hands out a writable `ref`; a shared borrow is a system's [`Res<T>`](abyss.core.res-1.md), scoped by the schedule.

## Type parameters

- `T`: The resource's struct type.

## Properties

### Value

```csharp
public ref T Value { get; }
```

The resource's value. Writing to it writes to the world.

## Methods

### Dispose

```csharp
public void Dispose()
```

Gives the borrow back.
