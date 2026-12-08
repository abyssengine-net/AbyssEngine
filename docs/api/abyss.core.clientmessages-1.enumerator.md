# ClientMessages\<T\>.Enumerator

Struct in `Abyss.Core`, inside [ClientMessages\<T\>](abyss.core.clientmessages-1.md), from `Abyss.Core`.

Walks the messages.

```csharp
public ref struct ClientMessages<T>.Enumerator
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
