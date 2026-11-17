# AbyssComponentAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a plain-data struct as a component the engine should be able to describe.

```csharp
public sealed class AbyssComponentAttribute : Attribute
```

## Remarks

A component registered without a field table is only a size and an alignment: stored and written whole, but with no names to show or offsets to edit. This gives a game's component its table.

**The generator does not write offsets down:** it emits code measuring each from a real value, so the table is what the CLR chose for this build, as the Rust side takes every offset from `offset_of!` or reflection. A typed layout goes quietly wrong once the struct changes.

The struct must be `partial`, as the generator adds members. Fields the engine cannot describe are skipped with a warning, not a build error.

```csharp
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Spin
{
    public float Speed;
    public float Phase;
}

ComponentType<Spin> spin = Spin.Register(world);
```

## Properties

### Name

```csharp
public string? Name { get; set; }
```

The name the engine knows the component by; defaults to the type name.

It is what an inspector shows and what a saved scene would name, so it is worth setting when the CLR type name is an implementation detail.

### Page

```csharp
public string? Page { get; set; }
```

The page that documents the component, which the **?** on its header in the editor's Inspector opens, as F1 does with the pointer over it: a whole address, `https://example.com/docs/spin`, or a page of the Abyss Manual by its path there, `manual/concepts/ecs`, opened at the editor's own version.

Without one, a component of the engine's or of an official package has its page in the Scripting API, and any other has no **?**.
