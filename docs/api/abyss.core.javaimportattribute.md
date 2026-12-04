# JavaImportAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a `static partial` method whose body the engine writes: on Android it calls the static Java method of the same name, camel-cased, in the Java class named after its class in its package's Android namespace (`Billing.PriceOf` in the package `acme.billing` calls `acme.billing.Billing.priceOf`, kept in the package's `android/java`), and in the editor and on other platforms the same method of its class's stand-in ([`JavaStandInAttribute`](abyss.core.javastandinattribute.md)).

```csharp
public sealed class JavaImportAttribute : Attribute
```

## Remarks

What crosses: `bool`, `int`, `long`, `float`, `double`, `string` and `byte[]`, as Java's `boolean`, `int`, `long`, `float`, `double`, `String` and `byte[]`; a string or an array may be null. A class, record, struct, array or list crosses as JSON in a `String`, written and read as for [`JSImportAttribute`](abyss.core.jsimportattribute.md): member and enum names camel-cased; Java reads it with `org.json`. Java's null is a null one, and a result that is not nullable refuses it.

A method returning a value calls on the thread that calls it, attached to Java for it. A method returning `Task` or `Task<TResult>` gives the Java method a `net.abyssengine.Reply` as its last argument, which Java settles later, from any thread, with `done` or `fail`; the task finishes at the start of the game's next frame, on the engine thread. What Java throws, a Reply failed, or a class or a method that is not there, arrives as a [`JavaException`](abyss.core.javaexception.md) with Java's message. Only a package's methods call Java, as its `android` folder holds the Java they call.
