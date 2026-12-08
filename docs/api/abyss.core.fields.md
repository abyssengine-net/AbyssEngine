# Fields

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's components' fields a tween moves ([`World.Tween`](abyss.core.world.md#tweent-1)), each typed by what it holds. A game's build writes the game's own `Fields`, with these, the game's components' fields and those of the packages it uses beside them, each a package's under its full name: `Fields.Transform.Translation`, `Fields.Wobble.Offset`, `Fields.Abyss.Physics2D.Rigidbody2D.LinearVelocity`.

```csharp
public static class Fields
```
