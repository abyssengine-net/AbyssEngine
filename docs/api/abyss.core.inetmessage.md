# INetMessage

Interface in `Abyss.Core`, from `Abyss.Core`.

A message the game sends over the network: what the build makes of a struct marked [`NetMessageAttribute`](abyss.core.netmessageattribute.md).

```csharp
public interface INetMessage
```

## Properties

### NetMessageId

```csharp
ulong NetMessageId { get; }
```

The message's number, the same in every copy of the game: made of its type's full name.

### NetMessageChannel

```csharp
NetChannel NetMessageChannel { get; }
```

How it is delivered.
