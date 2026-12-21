# AdKind

Enum in `Abyss.Ads`, from `Abyss.Ads`.

What an ad slot shows.

```csharp
public enum AdKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Banner` | 0 | A strip at the top or the bottom of the screen, over the game while the game shows it, which the network refreshes by itself. |
| `Interstitial` | 1 | A full-screen ad between two parts of the game, such as two levels, which the player closes. |
| `Rewarded` | 2 | A full-screen ad the player chooses to watch for a reward, such as an extra life: the reward is the game's to give once it was watched. |
