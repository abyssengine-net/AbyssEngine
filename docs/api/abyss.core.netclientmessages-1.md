# NetClientMessages\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

The messages of one kind a player received this frame: what `foreach` walks, allocating nothing.

```csharp
public readonly struct NetClientMessages<T> where T : unmanaged, INetMessage
```

## Type parameters

- `T`: The message.

## Methods

### GetEnumerator

```csharp
public NetClientMessages<T>.Enumerator GetEnumerator()
```

Walks them, in the order they arrived.
