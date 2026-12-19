# KnotMode

Enum in `Abyss.Core`, from `Abyss.Core`.

How a spline turns at a knot.

```csharp
public enum KnotMode : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Auto` | 0 | Smooth through its neighbors, its handles worked out from where they are. |
| `Mirrored` | 1 | Its handles in line and as long: [`SplineKnot.HandleOut`](abyss.core.splineknot.md#handleout) as set, the In one its opposite. |
| `Broken` | 2 | Each handle as set, for a sharp turn that still curves. |
| `Corner` | 3 | No handles: straight toward each neighbor. |
