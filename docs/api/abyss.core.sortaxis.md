# SortAxis

Enum in `Abyss.Core`, from `Abyss.Core`.

What decides between two sprites of one sorting layer and one order.

```csharp
public enum SortAxis
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Z` | 0 | The one further along +Z is drawn over the other, as Bevy draws sprites by themselves. |
| `Y` | 1 | The one lower in the world is drawn over the other, as in a game seen from above. |
