# NetChannel

Enum in `Abyss.Core`, from `Abyss.Core`.

How a message is delivered.

```csharp
public enum NetChannel : byte
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Unreliable` | 0 | Maybe, and in any order: what is sent again and again anyway, such as where something is. |
| `Reliable` | 1 | Surely, in any order: what must arrive, alone, such as a pickup taken. |
| `ReliableOrdered` | 2 | Surely, and in the order sent: what must arrive and builds on what came before, such as a chat line. |
