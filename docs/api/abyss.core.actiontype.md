# ActionType

Enum in `Abyss.Core`, from `Abyss.Core`.

What an input action's value is.

```csharp
public enum ActionType
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Button` | 0 | Pressed or not, with how far between zero and one: a key, a trigger. |
| `Axis` | 1 | One number, negative one to one: a stick's one direction, two keys for less and more. |
| `Vector2` | 2 | Two numbers, up positive: a stick, four keys, the mouse's motion. |
