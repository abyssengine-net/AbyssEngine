# SourceKind

Enum in `Abyss.Core`, from `Abyss.Core`.

Which device a [`BindingSource`](abyss.core.bindingsource.md) is on, and what of it.

```csharp
public enum SourceKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Key` | 0 | A key. |
| `Mouse` | 1 | The mouse: a button, its motion, wheel or position. |
| `Button` | 2 | A gamepad's button. |
| `Axis` | 3 | One direction of a gamepad's stick. |
| `Stick` | 4 | A gamepad's stick, both directions. |
