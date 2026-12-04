# SwiftExportAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a static method of a package's that its Swift calls: the engine writes the Swift static function of the same name, camel-cased, of the Swift type named after its class, its parameters labeled with their names (`Billing.Bought(string purchase)` in the package `acme.billing` is Swift's `Billing.bought(purchase:)`, which the package's Swift declares the type of). Swift may call it from any thread, and it returns at once: the method runs at the start of the game's next frame, on the engine thread, where the game may change the world, in the order Swift called. The same types cross as for [`SwiftImportAttribute`](abyss.core.swiftimportattribute.md); it returns nothing, and what it throws is said in the log.

```csharp
public sealed class SwiftExportAttribute : Attribute
```
