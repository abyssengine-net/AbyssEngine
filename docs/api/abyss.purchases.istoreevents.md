# IStoreEvents

Interface in `Abyss.Purchases`, from `Abyss.Purchases`.

What a store tells the game of between calls: a purchase that arrived, and owning that changed. Safe from any thread: what it is told is taken to the engine thread.

```csharp
public interface IStoreEvents
```

## Methods

### Arrived

```csharp
void Arrived(StorePurchase purchase)
```

A purchase is paid for and not finished: one left unfinished as the game last ran, one whose payment came through after it was deferred, one bought outside the game. Granted unless it was already, and finished; telling it again grants nothing twice.

**Parameters**

- `purchase`

### OwnershipChanged

```csharp
void OwnershipChanged()
```

What the player owns changed outside a purchase: a refund, a subscription run out or renewed.
