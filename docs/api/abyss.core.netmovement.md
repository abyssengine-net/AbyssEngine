# NetMovement

Enum in `Abyss.Core`, from `Abyss.Core`.

Who moves a [`Networked`](abyss.core.networked.md) entity: its [`Networked.Movement`](abyss.core.networked.md#movement).

```csharp
public enum NetMovement : byte
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Server` | 0 | The server: its owner's copy is where the server has it, a little behind, like every other. |
| `Owner` | 1 | Its owner: the owner's copy keeps the Transform the owner's systems give it, which is sent to the server and from there to everyone else. At once for its owner, and as the owner says: a cheat can put it anywhere. |
| `Predicted` | 2 | The server, and its owner's game ahead of it: the owner's copy moves at once by the owner's inputs, run by the fixed systems marked [`AbyssSystemAttribute.Predicted`](abyss.core.abysssystemattribute.md#predicted), and is put where the server has it as the server's state of each step comes back, its steps since run again. |
