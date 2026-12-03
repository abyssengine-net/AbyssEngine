# JavaStandInAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a class whose static methods answer the [`JavaImportAttribute`](abyss.core.javaimportattribute.md) methods of [`JavaStandInAttribute.Of`](abyss.core.javastandinattribute.md#of) in the editor and anywhere but on Android, where there is no Java: each the method of the same name, parameters and result. A method it has none for gives its result's default there, and says so once in the log.

```csharp
public sealed class JavaStandInAttribute : Attribute
```

## Constructors

### JavaStandInAttribute

```csharp
public JavaStandInAttribute(Type of)
```

Marks a class whose static methods answer the [`JavaImportAttribute`](abyss.core.javaimportattribute.md) methods of [`JavaStandInAttribute.Of`](abyss.core.javastandinattribute.md#of) in the editor and anywhere but on Android, where there is no Java: each the method of the same name, parameters and result. A method it has none for gives its result's default there, and says so once in the log.

**Parameters**

- `of`: The class whose `[JavaImport]` methods it answers.

## Properties

### Of

```csharp
public Type Of { get; }
```

The class whose `[JavaImport]` methods it answers.
