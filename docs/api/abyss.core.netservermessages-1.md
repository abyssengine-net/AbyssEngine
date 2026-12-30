# NetServerMessages\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

The messages of one kind a server received this frame, each with its sender: what `foreach` walks, allocating nothing.

```csharp
public readonly struct NetServerMessages<T> where T : unmanaged, INetMessage
```

## Type parameters

- `T`: The message.

## Methods

### GetEnumerator

```csharp
public NetServerMessages<T>.Enumerator GetEnumerator()
```

Walks them, in the order they arrived.
