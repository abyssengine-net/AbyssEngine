# SwiftStandInAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a class whose static methods answer the [`SwiftImportAttribute`](abyss.core.swiftimportattribute.md) methods of [`SwiftStandInAttribute.Of`](abyss.core.swiftstandinattribute.md#of) in the editor and anywhere but on iOS, where there is no Swift: each the method of the same name, parameters and result. A method it has none for gives its result's default there, and says so once in the log.

```csharp
public sealed class SwiftStandInAttribute : Attribute
```

## Constructors

### SwiftStandInAttribute

```csharp
public SwiftStandInAttribute(Type of)
```

Marks a class whose static methods answer the [`SwiftImportAttribute`](abyss.core.swiftimportattribute.md) methods of [`SwiftStandInAttribute.Of`](abyss.core.swiftstandinattribute.md#of) in the editor and anywhere but on iOS, where there is no Swift: each the method of the same name, parameters and result. A method it has none for gives its result's default there, and says so once in the log.

**Parameters**

- `of`: The class whose `[SwiftImport]` methods it answers.

## Properties

### Of

```csharp
public Type Of { get; }
```

The class whose `[SwiftImport]` methods it answers.
