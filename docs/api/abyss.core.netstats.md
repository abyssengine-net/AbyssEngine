# NetStats

Record struct in `Abyss.Core`, from `Abyss.Core`.

How a connection is doing, as it measures itself; all zero where there is no connection, as for a host's own player.

```csharp
public readonly record struct NetStats
```

## Constructors

### NetStats

```csharp
public NetStats(float RoundTripTime, float PacketLoss, float BytesSentPerSecond, float BytesReceivedPerSecond, int CorrectionsPerSecond)
```

How a connection is doing, as it measures itself; all zero where there is no connection, as for a host's own player.

**Parameters**

- `RoundTripTime`: Seconds from a packet sent to its being answered, smoothed: what a game shows as its ping, in milliseconds, times 1000.
- `PacketLoss`: The share of packets lost lately, 0 to 1.
- `BytesSentPerSecond`: Bytes sent a second, lately.
- `BytesReceivedPerSecond`: Bytes received a second, lately.
- `CorrectionsPerSecond`: How many times, over the last second, a player put the copies it predicts where the server has them ([`NetMovement.Predicted`](abyss.core.netmovement.md)): none while its prediction agrees with the server; on a server, none.

## Properties

### RoundTripTime

```csharp
public float RoundTripTime { get; init; }
```

Seconds from a packet sent to its being answered, smoothed: what a game shows as its ping, in milliseconds, times 1000.

### PacketLoss

```csharp
public float PacketLoss { get; init; }
```

The share of packets lost lately, 0 to 1.

### BytesSentPerSecond

```csharp
public float BytesSentPerSecond { get; init; }
```

Bytes sent a second, lately.

### BytesReceivedPerSecond

```csharp
public float BytesReceivedPerSecond { get; init; }
```

Bytes received a second, lately.

### CorrectionsPerSecond

```csharp
public int CorrectionsPerSecond { get; init; }
```

How many times, over the last second, a player put the copies it predicts where the server has them ([`NetMovement.Predicted`](abyss.core.netmovement.md)): none while its prediction agrees with the server; on a server, none.
