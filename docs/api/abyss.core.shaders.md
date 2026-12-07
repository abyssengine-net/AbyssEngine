# Shaders

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's own shader keys: [`Shaders.Standard`](abyss.core.shaders.standard.md), the values of Bevy's own surface. A game's or a package's build writes its own `Shaders` beside this one - a key for each of its shaders, and `Standard` with them - so game code reaches both through one name: `Shaders.Glow.Speed`, `Shaders.Standard.Color`.

```csharp
public static class Shaders
```
