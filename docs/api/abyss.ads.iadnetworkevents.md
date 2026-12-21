# IAdNetworkEvents

Interface in `Abyss.Ads`, from `Abyss.Ads`.

What a network tells the game of between calls. Safe from any thread: what it is told is taken to the engine thread.

```csharp
public interface IAdNetworkEvents
```

## Methods

### BannerMoved

```csharp
void BannerMoved(SafeArea covered)
```

What the banner covers of the screen changed: it showed, the phone turned, or it went, as [`SafeArea.None`](abyss.core.safearea.md#none). How far in from each edge it reaches, in the screen's logical pixels, the safe area beside it included: a banner at the bottom is how far up from the bottom edge its top is.

**Parameters**

- `covered`
