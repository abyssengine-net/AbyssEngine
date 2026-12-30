# NetClientMessages\<T\>.Enumerator

Struct in `Abyss.Core`, inside [NetClientMessages\<T\>](abyss.core.netclientmessages-1.md), from `Abyss.Core`.

Walks the messages.

```csharp
public ref struct NetClientMessages<T>.Enumerator
```

## Properties

### Current

```csharp
public T Current { get; private set; }
```

The message it is at.

## Methods

### MoveNext

```csharp
public bool MoveNext()
```

Moves to the next message of this kind; false past the last.
