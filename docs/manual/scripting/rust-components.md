# Components from Rust and Bevy

C# can read and write components it didn't declare, such as Bevy's own, a Bevy plugin's, or those in your Rust crate. The engine reports where each field sits in a layout, and C# reads the field there. `Transform` and `GlobalTransform` have C# structs of their own (see [Transforms and parents](transforms.md)). [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component) introduces the idea.

## Finding a component by name

`world.LayoutOf(name)` finds a component and describes it:

```csharp
ComponentLayout light = world.LayoutOf("PointLight");
ComponentField range = light["range"];
```

It matches the short name, or the full Rust path when two types share a name. A Bevy plugin's component needs to derive `Reflect` with `#[reflect(Component)]`, as most do. For your own crate's, see [Rust in a game](../concepts/rust.md#components-and-resources). An unknown name throws an `AbyssException`, and `world.ComponentByName(name)` returns null instead.

| `ComponentLayout` member | Description |
| --- | --- |
| `Component` | The name it was found by. |
| `Id` | Its `ComponentId`. |
| `Size` | Bytes per value, and the distance from one row's value to the next. |
| `Fields` | The fields the engine describes, each a `ComponentField`. |
| `this[name]`, `Has(name)` | A field by name, or whether it's described. |
| `Read()`, `Write()` | Terms for a system's query, as on a `ComponentType<T>`. |

## The fields a layout describes

A `ComponentField` has its `Name` as Rust spells it, its `Offset` in bytes, its `Kind`, its `Count` of values and its `Size`. `F32`, `F64`, `I8` to `I64`, `U8` to `U64` and `Bool` fields read as the matching C# type. An `Entity` field, such as the parent in Bevy's `ChildOf`, reads as a `ulong`, and the layout of a component holding one refuses `Write()` (see [Reading parents](transforms.md#reading-parents)).

A struct inside the component is flattened into dotted names, such as `offset.x`, and a fixed-size array such as `[u32; 2]` is one field with a `Count` of 2. Other fields, such as a `Handle`, a `String`, a `Vec` or a `u128`, aren't in the layout. Enums are read and written whole (see [Enums](#enums)).

## Reading and writing fields in a system

Query the component with its layout's terms, and reach each field through a view. `T` must match the field's kind:

```csharp
schedule.Add("Dim lights", [light.Write()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        FieldView<float> ranges = chunk.GetFieldView<float>(0, range);
        for (int row = 0; row < ranges.Length; row++)
        {
            ranges[row] *= 0.99f;
        }
    }
});
```

`GetFieldView` gives a `FieldView<T>` of a `Write()` column, and `view[row]` is a `ref` to the field's value in that row. To only read, use `GetReadOnlyFieldView`, which takes any column and gives a `ReadOnlyFieldView<T>` whose values can't be written. `GetFieldView` refuses a `Read()` column and an `Entity` field. For an array field, `view[row, element]` reaches one value.

`GetSpan` refuses these components, because bytes you write may not be a valid handle, enum or string. `GetReadOnlySpan` reads the bytes of any component. A field view is slower than a span, so for data you control, declare the component in C#.

## Between frames

Between frames, such as in a flow, read and write one entity's component through the world:

```csharp
world.WriteComponent(lamp, light.Id, range.Offset, BitConverter.GetBytes(12f));

byte[] held = new byte[light.Size];
world.ReadComponent(lamp, light.Id, held);
```

`ReadComponent` copies the whole value of any component. `WriteComponent` works only inside one described field, or on a component declared in C#.

## Enums

The engine reads and writes enums whole, as JSON in Bevy's format:

```csharp
IReadOnlyDictionary<string, string> held = world.ChoicesIn(lamp, light.Id);   // "color" and its value
world.SetChoice(lamp, light.Id, "color", """{"Srgba":{"red":1.0,"green":0.5,"blue":0.2,"alpha":1.0}}""");
```

`world.ChoicesOf(id)` lists a component's enums, each a `ComponentChoice` with a `Path` and its `Variants`. A value passed to `SetChoice` can leave fields out. They keep what they held, or take their defaults when the value picks another variant. An enum that can hold an entity can't be reached this way.

## Putting one on an entity

A command buffer can't spawn or add a component from Bevy, a plugin or your crate. Add one between frames instead:

```csharp
ComponentId pointLight = world.ComponentByName("PointLight")!.Value;
world.AddComponent(lamp, pointLight);   // its own default value, with what it requires
```

`AddComponent` gives the type's default value, plus whatever the type requires, as **Add Component** does in the Inspector. It returns false if the entity already has the component, and throws for a Rust type without `#[reflect(Component, Default)]`. `world.RemoveComponent(entity, id)` removes it. Inside a system, both calls would make its chunks stale.

## Finding out what an entity carries

| Call | Description |
| --- | --- |
| `world.ComponentsOf(entity)` | The ids of the entity's components. |
| `world.NameOf(id)` | The shortest name that finds the component again. |
| `world.LayoutOf(id)` | Its layout, or null when the engine describes none of it. |
| `world.ChoicesOf(id)` | The enums it holds. |
| `world.TraitsOf(id)` | Its `ComponentTraits`, such as whether it has a Rust type, is plain data, can be added or is only partly described. |
| `world.Entities(skip, rows, out int total)` | The world's entities a page at a time, for a tool or a debug screen. |

## In the Scripting API

- [ComponentLayout](../../api/abyss.core.componentlayout.md) and [ComponentField](../../api/abyss.core.componentfield.md): where a component's fields are.
- [FieldView\<T\>](../../api/abyss.core.fieldview-1.md) and [ReadOnlyFieldView\<T\>](../../api/abyss.core.readonlyfieldview-1.md): one field of every row in a chunk, to write or to read.
- [FieldKind](../../api/abyss.core.fieldkind.md): the kinds of field a layout describes.
- [ComponentChoice](../../api/abyss.core.componentchoice.md) and [ChoiceVariant](../../api/abyss.core.choicevariant.md): an enum and its variants.
- [ComponentTraits](../../api/abyss.core.componenttraits.md): what kind of component an id names.
- [World](../../api/abyss.core.world.md): `LayoutOf`, `ComponentByName`, `ReadComponent`, `WriteComponent`, `AddComponent`, `ChoicesIn` and `SetChoice`.

## See also

- [Rust in a game](../concepts/rust.md)
- [Systems and schedules](systems.md)
- [Transforms and parents](transforms.md)
