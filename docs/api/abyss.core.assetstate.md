# AssetState

Enum in `Abyss.Core`, from `Abyss.Core`.

How far along an asset's load is: one read from disk is not finished when it is asked for.

```csharp
public enum AssetState : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `NotLoaded` | 0 | Nothing is on its way, which for a created asset is normal. |
| `Loading` | 1 | Asked for, not arrived. |
| `Loaded` | 2 | The bytes are in the world. |
| `Failed` | 3 | The file was missing, unreadable, or not what it claimed to be. |
| `Unloaded` | 4 | Let go of, and nothing held it any more, so it has gone and its id names nothing: what a game streaming a level out waits for. |
| `Missing` | 5 | Its file is not there - deleted while it was loaded, or gone before a scene named it - and what stands for it is drawn in its place, magenta, until the file is back; see [`World.MissingMaterial`](abyss.core.world.md#missingmaterial). |
