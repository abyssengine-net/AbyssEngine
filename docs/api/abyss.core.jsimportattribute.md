# JSImportAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a `static partial` method whose body the engine writes: in a browser it calls the camel-cased function of the same name that the game's `web/<Class>.js` exports (`Ads.ShowRewarded` calls `showRewarded` in `web/Ads.js`), and in the editor and desktop builds the same method of its class's stand-in ([`JSStandInAttribute`](abyss.core.jsstandinattribute.md)).

```csharp
public sealed class JSImportAttribute : Attribute
```

## Remarks

What crosses: `bool`, numbers, `string`, enums as camel-cased names, classes, records and structs as plain objects of their camel-cased public members, arrays and lists, and null. A `long` beyond 2^53 loses its last digits, as every JavaScript number does.

A promise is a `Task`: a method returning `Task<TResult>` awaits the function's promise and continues on the engine thread at the start of a frame, like the game's other async code. A method returning a value takes the function's result at once, and fails if given a promise. An exception thrown by the page arrives as a [`JSException`](abyss.core.jsexception.md) with its message. The build warns of a method whose function its script does not export (ABYSS035).
