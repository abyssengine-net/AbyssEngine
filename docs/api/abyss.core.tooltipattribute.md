# TooltipAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

What the inspector says about a field when the pointer rests on its name.

```csharp
public sealed class TooltipAttribute : Attribute
```

## Remarks

On a field holding a struct it is the row's; a field inside that struct can have its own, which is shown on its own box.

## Constructors

### TooltipAttribute

```csharp
public TooltipAttribute(string tooltip)
```

What the inspector says about a field when the pointer rests on its name.

**Parameters**

- `tooltip`: The words to show.

On a field holding a struct it is the row's; a field inside that struct can have its own, which is shown on its own box.

## Properties

### Tooltip

```csharp
public string Tooltip { get; }
```

The words to show.
