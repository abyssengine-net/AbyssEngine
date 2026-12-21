# AdsPlugin

Class in `Abyss.Ads`, from `Abyss.Ads`.

Ads as a plugin: the [`Ads`](abyss.ads.ads.md) service, made each time the game plays from Project Settings \> Ads, and its network picked as the game starts - Test Ads in the editor, else the one a network's package added for where the game runs.

```csharp
public sealed class AdsPlugin : IPlugin
```

## Remarks

It is built before the plugins of the packages that need it, a network's, and before the game's own, so each finds the service as it builds: a network's package to add its network, the game to show a banner from its start. Its [`AdsPlugin.BeforeFirstScene`](abyss.ads.adsplugin.md#beforefirstscene) runs before theirs too, so the network is picked by the time the game's own runs.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### BeforeFirstScene

```csharp
public Task BeforeFirstScene(GameStart start)
```

Picks the network, once every plugin has built and given the networks it has, and starts it: ads loaded, and consent asked where Project Settings \> Ads says so. The game's start doesn't wait for the network.

**Parameters**

- `start`: The game starting.
