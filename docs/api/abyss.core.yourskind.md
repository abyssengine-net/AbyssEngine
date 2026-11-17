# YoursKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What a game's copy has done to a file the version changes, where it has done anything.

```csharp
public enum YoursKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Untouched` | 0 | Nothing: the copy's is the original's. |
| `Changed` | 1 | The copy's differs from the original's. |
| `Added` | 2 | The copy has one where the original had none. |
| `Deleted` | 3 | The copy has none where the original had one. |
