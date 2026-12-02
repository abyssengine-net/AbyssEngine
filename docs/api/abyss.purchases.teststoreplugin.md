# TestStorePlugin

Class in `Abyss.Purchases`, from `Abyss.Purchases`.

The editor's Test Store, which the game buys in as it plays there, and its window, Window \> Purchases \> Test Store: what it asks of each purchase, and what it keeps.

```csharp
public sealed class TestStorePlugin : IPlugin
```

## Remarks

Built as the editor opens the game, and kept while it plays, so the store's purchases, kept in the project's cache, outlive each Play.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
