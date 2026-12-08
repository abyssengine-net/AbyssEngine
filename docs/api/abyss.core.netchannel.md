# NetChannel

Enum in `Abyss.Core`, from `Abyss.Core`.

How a message is delivered.

```csharp
public enum NetChannel : byte
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Unreliable` | 0 | Maybe, and in any order: what matters little if lost and is soon stale, such as a spark or a sound. |
| `Reliable` | 1 | Surely, in any order: what must arrive, alone, such as a pickup taken. |
| `ReliableOrdered` | 2 | Surely, and in the order sent: what must arrive and builds on what came before, such as a chat line. |
| `UnreliableSequenced` | 3 | Maybe, and never older than a message of this channel already read, which drops one that arrives after a message sent later: what is sent again and again, where only the newest matters, such as where something is. |
