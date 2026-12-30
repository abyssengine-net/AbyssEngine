# NetServerMessages\<T\>.Enumerator

Struct in `Abyss.Core`, inside [NetServerMessages\<T\>](abyss.core.netservermessages-1.md), from `Abyss.Core`.

Walks the messages.

```csharp
public ref struct NetServerMessages<T>.Enumerator
```

## Properties

### Current

```csharp
public NetReceived<T> Current { get; private set; }
```

The message it is at.

## Methods

### MoveNext

```csharp
public bool MoveNext()
```

Moves to the next message of this kind; false past the last.
