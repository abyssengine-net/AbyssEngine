# KeyEase

Enum in `Abyss.Core`, from `Abyss.Core`.

How a clip's curve goes on from a key to the next.

```csharp
public enum KeyEase
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Curve` | 0 | As its curve says: smooth where the curve is, straight where it is not. |
| `Smooth` | 1 | A cubic to the next key, its slope at each of the two the slope between the keys either side. |
| `Linear` | 2 | A straight line to the next key. |
| `Constant` | 3 | The key's value held until the next key, which it then jumps to. |
