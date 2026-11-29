# JSExportAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a static method the page calls: the build's `game.js` exposes it to the game's scripts on its class, camel-cased (`Game.Pause` as `Game.pause()`), returning a promise of its result, since it runs at the start of the game's next frame, on the engine thread, where the game may change the world. The same types cross as for [`JSImportAttribute`](abyss.core.jsimportattribute.md); an exception it throws rejects the promise with its message.

```csharp
public sealed class JSExportAttribute : Attribute
```
