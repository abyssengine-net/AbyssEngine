# ServerMessages\<T\>.Enumerator

Struct in `Abyss.Core`, inside [ServerMessages\<T\>](abyss.core.servermessages-1.md), from `Abyss.Core`.

Walks the messages.

```csharp
public ref struct ServerMessages<T>.Enumerator
```

## Properties

### Current

```csharp
public Received<T> Current { get; private set; }
```

The message it is at.

## Methods

### MoveNext

```csharp
public bool MoveNext()
```

Moves to the next message of this kind; false past the last.
