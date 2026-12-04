# PurchasesPlugin

Class in `Abyss.Purchases`, from `Abyss.Purchases`.

Purchases as a plugin: the [`Purchases`](abyss.purchases.purchases.md) service, made each time the game plays from Project Settings \> Purchases, and its store picked as the game starts - the Test Store in the editor, else the one a store's package added for where the game runs.

```csharp
public sealed class PurchasesPlugin : IPlugin
```

## Remarks

It is built before the plugins of the packages that need it, a store's, and before the game's own, so each finds the service as it builds: a store's package to add its store, the game to give it what grants a purchase. Its [`PurchasesPlugin.BeforeFirstScene`](abyss.purchases.purchasesplugin.md#beforefirstscene) runs before theirs too, so the store is picked by the time the game's own runs, and the game can ask Purchases from there.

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

Picks the store, once every plugin has built and given the stores it has, and starts reaching it. The game's start doesn't wait for the store: a call the game makes meanwhile waits for it instead.

**Parameters**

- `start`: The game starting.
