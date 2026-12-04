# SwiftImportAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a `static partial` method whose body the engine writes: on iOS it calls the static Swift function of the same name, camel-cased, of the Swift type named after its class in its package's Swift (`Billing.PriceOf(string product)` in the package `acme.billing` calls `Billing.priceOf(product:)`, kept in the package's `ios/swift`), and in the editor and on other platforms the same method of its class's stand-in ([`SwiftStandInAttribute`](abyss.core.swiftstandinattribute.md)).

```csharp
public sealed class SwiftImportAttribute : Attribute
```

## Remarks

Its parameters are the Swift function's, labeled with their names: `bool`, `int`, `long`, `float`, `double`, `string` and `byte[]` cross as Swift's `Bool`, `Int32`, `Int64`, `Float`, `Double`, `String` and `Data`, a nullable string or array as an optional. A class, record, struct, array or list crosses as JSON in a `String`, written and read as for [`JSImportAttribute`](abyss.core.jsimportattribute.md): member and enum names camel-cased, as Swift's `JSONEncoder` and `JSONDecoder` name a `Codable` type's. Its result may be Swift's optional either way: a result that is not nullable refuses Swift's nil.

The engine writes the Swift that calls the function too, and compiles it with the package's Swift: a function that is not there, or takes or gives another type, stops the build, by swiftc's error. The call runs on the thread that makes it. What the function throws arrives as a [`SwiftException`](abyss.core.swiftexception.md) with its message. Only a package's methods call Swift, as its `ios` folder holds the Swift they call.

A method returning `Task` or `Task<TResult>` calls a Swift `async throws` function, in a Swift task of its own, and returns at once: the task finishes at the start of the game's next frame, on the engine thread, with what the function returned, or failed with a [`SwiftException`](abyss.core.swiftexception.md) with what it threw.
