# PackageSource

Enum in `Abyss.Core`, from `Abyss.Core`.

Where a game's package came from, as its list keeps it ([`PackageList`](abyss.core.packagelist.md)).

```csharp
public enum PackageSource
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Abyss` | 0 | The Abyss Registry: one of the engine's own packages, its id under `abyss.` ([`PackageList.EnginePrefix`](abyss.core.packagelist.md#engineprefix)), put back from a registry wherever its folder is missing. |
| `Assets` | 1 | The person's own: a registry's package that is not the engine's, one they exported from a game or added from a file, and once there are accounts one they bought or uploaded. Always kept in git. |
| `Project` | 2 | Made in this game with New Package, and in no registry of its own. Always kept in git. |
