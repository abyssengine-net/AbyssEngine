# PatternAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Text of settings that are a class that must match a regular expression, written whole: `^[a-z0-9_.]+$`. Blank text is not checked; [`RequiredAttribute`](abyss.core.requiredattribute.md) asks for some. Project Settings says where it does not match, and Play and Build wait for it.

```csharp
public sealed class PatternAttribute : Attribute
```

## Constructors

### PatternAttribute

```csharp
public PatternAttribute(string pattern)
```

Text of settings that are a class that must match a regular expression, written whole: `^[a-z0-9_.]+$`. Blank text is not checked; [`RequiredAttribute`](abyss.core.requiredattribute.md) asks for some. Project Settings says where it does not match, and Play and Build wait for it.

**Parameters**

- `pattern`: The regular expression, as .NET writes one.

## Properties

### Pattern

```csharp
public string Pattern { get; }
```

The regular expression the text must match.
