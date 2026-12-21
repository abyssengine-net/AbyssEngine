# TestAdsPlugin

Class in `Abyss.Ads`, from `Abyss.Ads`.

The editor's Test Ads, which the game's ads come from as it plays there: its window, Window \> Ads \> Test Ads, what it is set to and the answers to what it shows; and its drawing over the Game view, a stand-in for each ad shown.

```csharp
public sealed class TestAdsPlugin : IPlugin
```

## Remarks

Built as the editor opens the game, and kept while it plays, so what it is set to, kept in the project's cache, outlives each Play.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
