# Received\<T\>

Record struct in `Abyss.Core`, from `Abyss.Core`.

A message a server received, and the player who sent it.

```csharp
public readonly record struct Received<T> where T : unmanaged, INetMessage
```

## Type parameters

- `T`: The message.

## Constructors

### Received

```csharp
public Received(NetPlayer From, T Message)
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
