# JavaExportAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a static method of a package's that its Java calls: the static `native` method of the same name, camel-cased, that the Java class named after its class declares (`Billing.Bought` in the package `acme.billing` answers `static native void bought(String purchase)` of `acme.billing.Billing`). Java may call it from any thread, and it returns at once: the method runs at the start of the game's next frame, on the engine thread, where the game may change the world, in the order Java called. The same types cross as for [`JavaImportAttribute`](abyss.core.javaimportattribute.md); it returns nothing, and what it throws is said in the log.

```csharp
public sealed class JavaExportAttribute : Attribute
```
