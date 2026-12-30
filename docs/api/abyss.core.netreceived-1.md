# NetReceived\<T\>

Record struct in `Abyss.Core`, from `Abyss.Core`.

A message a server received, and the player who sent it.

```csharp
public readonly record struct NetReceived<T> where T : unmanaged, INetMessage
```

## Type parameters

- `T`: The message.

## Constructors

### NetReceived

```csharp
public NetReceived(NetPlayer From, T Message)
```

A message a server received, and the player who sent it.

**Parameters**

- `From`: The player who sent it.
- `Message`: What they sent.

## Properties

### From

```csharp
public NetPlayer From { get; init; }
```

The player who sent it.

### Message

```csharp
public T Message { get; init; }
```

What they sent.
