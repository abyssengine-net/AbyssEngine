# Components from Rust and Bevy

C# can read and write components it didn't declare, such as Bevy's own, a Bevy plugin's, or those in your Rust crate. The Rust compiler decides where their fields go, so the engine reports each field's offset in a layout, and C# reads the field there in Bevy's memory. `Transform` and `GlobalTransform` have C# structs of their own (see [Transforms and parents](transforms.md)). [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component) introduces the idea.

## Finding a component by name

`world.LayoutOf(name)` finds a component and describes it:

```csharp
ComponentLayout light = world.LayoutOf("PointLight");
ComponentField range = light["range"];
```

The engine looks for the name among its own components, then those declared in C#, then Bevy's type registry. It matches the short name, or the full Rust path when two types share a name. A Bevy plugin's component needs to derive `Reflect` with `#[reflect(Component)]`, as most do. For your own crate's, see [Rust in a game](../concepts/rust.md#components-and-resources). An unknown name throws an `AbyssException`, and `world.ComponentByName(name)` returns null instead.

| `ComponentLayout` member | Description |
| --- | --- |
| `Component` | The name it was found by. |
| `Id` | Its `ComponentId`. |
| `Size` | Bytes per value, which is also the distance from one row's value to the next. |
| `Fields` | The fields the engine describes, each a `ComponentField`. |
| `this[name]` | A field by name. Throws an `ArgumentException` if it isn't described. |
| `Has(name)` | Whether a field of that name is described. |
| `Read()`, `Write()` | Terms for a system's query, as on a `ComponentType<T>`. |

## The fields a layout describes

A `ComponentField` has the field's `Name` as Rust spells it, its `Offset` in bytes, its `Kind`, its `Count` of values and its `Size`. The engine describes fields of these kinds:

| `Kind` | Rust | Read in C# as |
| --- | --- | --- |
| `F32` | `f32` | `float` |
| `F64` | `f64` | `double` |
| `I8` | `i8` | `sbyte` |
| `U8` | `u8` | `byte` |
| `I16` | `i16` | `short` |
| `U16` | `u16` | `ushort` |
| `I32` | `i32` | `int` |
| `U32` | `u32` | `uint` |
| `I64` | `i64` | `long` |
| `U64` | `u64` | `ulong` |
| `Bool` | `bool` | `bool` |
| `Entity` | `Entity` | `ulong`, read-only |

A struct inside the component is flattened into dotted names, so Bevy's `Vec3` field `offset` becomes `offset.x`, `offset.y` and `offset.z`. A fixed-size array such as `[u32; 2]` is one field with a `Count` of 2.

Fields of other kinds, such as an asset `Handle`, a `String`, a `Vec` or a `u128`, aren't in the layout. Neither are enums, which you read and write whole (see [Enums](#enums)). A component with nothing describable has no fields, and you can still query for it. `world.TraitsOf(layout.Id)` has `ComponentTraits.Partial` set when part of a component is left out.

An `Entity` field, such as the parent in Bevy's `ChildOf`, reads as the entity's `ulong`. Parents change only through commands, so the layout of a component holding an entity refuses `Write()`. See [Reading parents](transforms.md#reading-parents).

## Reading and writing fields in a system

Query the component with its layout's terms, and read each field through a `FieldView<T>`. `T` must match the field's kind:

```csharp
ComponentLayout light = world.LayoutOf("PointLight");
ComponentField range = light["range"];
ComponentType<Pulse> pulse = world.Component<Pulse>();

schedule.Add("Pulse lights", [light.Write(), pulse.Write()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        FieldView<float> ranges = chunk.GetFieldView<float>(0, range);
        Span<Pulse> pulses = chunk.GetSpan<Pulse>(1);
        for (int row = 0; row < ranges.Length; row++)
        {
            pulses[row].Phase += pulses[row].Speed * context.DeltaTime;
            ranges[row] = pulses[row].Reach * (0.75f + (0.25f * MathF.Sin(pulses[row].Phase)));
        }
    }
});
```

`view[row]` is a `ref` to the field's value in that row. For an array field, `view[row, element]` reaches one value, and `CopyRowTo(row, span)` and `CopyRowFrom(row, span)` copy a row's values. A view of a `Read()` column refuses writes. `IsWritable` tells you which it is.

`GetSpan` refuses these components, because bytes you write may not be a valid handle, enum or string. Only components declared in C# and the engine's own, such as `Transform`, are plain data (`ComponentTraits.PlainData`). `GetReadOnlySpan` reads the bytes of any component.

A field view is slower than a span, because a field's values sit `Size` bytes apart. For data you control, a component declared in C# is faster.

Writing a component with a Rust type publishes Bevy's change ticks, so a Rust system with `Changed<T>` sees the write. See [Reacting to changes](systems.md#reacting-to-changes).

## Between frames

Code that runs between frames, such as a flow or a plugin hook, reads and writes one entity's component through the world:

```csharp
ComponentLayout light = world.LayoutOf("PointLight");
ComponentField range = light["range"];

world.WriteComponent(lamp, light.Id, range.Offset, BitConverter.GetBytes(12f));

byte[] held = new byte[light.Size];
world.ReadComponent(lamp, light.Id, held);
float now = BitConverter.ToSingle(held.AsSpan(range.Offset));
```

`ReadComponent` copies the whole value of any component. `WriteComponent` works only when the bytes land inside one described field, or the component was declared in C#, so you can't write the padding between fields. Bevy's change detection sees the write.

## Enums

The engine reads and writes enums whole, through Bevy's reflection, as JSON in Bevy's format. A `Visibility` reads as `"Hidden"`, and a color as in the sample below.

```csharp
ComponentLayout light = world.LayoutOf("PointLight");

IReadOnlyDictionary<string, string> held = world.ChoicesIn(lamp, light.Id);   // "color" and its value
world.SetChoice(lamp, light.Id, "color", """{"Srgba":{"red":1.0,"green":0.5,"blue":0.2,"alpha":1.0}}""");
```

`world.ChoicesOf(id)` lists a component's enums. Each is a `ComponentChoice` with a `Path`, empty when the component is itself an enum, and `Variants`, each with a `Name` and the `Value` that picks it. A value passed to `SetChoice` can leave fields out. They keep what they held, or take their defaults when the value picks another variant. `SetChoice` marks the component changed, so `Changed<T>` sees it. An enum that can hold an entity can't be reached this way.

## Putting one on an entity

A command buffer carries values as bytes, so it can't spawn or add a component from Bevy, a plugin or your crate. Add one between frames instead:

```csharp
ComponentId pointLight = world.ComponentByName("PointLight")!.Value;
world.AddComponent(lamp, pointLight);   // its own default value, with what it requires
```

`AddComponent` gives the type's default value, plus whatever the type requires, as **Add Component** does in the Inspector. A light brings the Transform it needs. It returns false and changes nothing if the entity already has the component, and throws for a Rust type without `#[reflect(Component, Default)]`. Write the fields afterward. `world.RemoveComponent(entity, id)` removes it and leaves what it required.

Both calls change the entity's components right away, so call them from a flow or a hook. Inside a system's loop, they'd make its chunks stale.

## Finding out what an entity carries

The Inspector is built on these calls, so a Bevy plugin's component shows up like `Transform`, with its described fields as rows and its enums as lists. The **Debug** view shows every component, the engine's bookkeeping included. Your code can do the same:

| Call | Description |
| --- | --- |
| `world.ComponentsOf(entity)` | The ids of the entity's components, in a stable order. |
| `world.NameOf(id)` | The shortest name that finds the component again, such as `Transform`, or a full path when two types share a name. |
| `world.LayoutOf(id)` | Its layout, or null when the engine describes none of it. |
| `world.ChoicesOf(id)` | The enums it holds. |
| `world.TraitsOf(id)` | Whether it has a Rust type (`Rust`), can be made from bytes (`PlainData`), is the engine's own (`Engine`), is computed by Bevy (`Computed`), can be added (`CanBeAdded`) or is only partly described (`Partial`). |
| `world.ReadComponent(entity, id, bytes)` | Its value, as bytes. |
| `world.EntityName(entity)` | The entity's name, or null. |

```csharp
foreach (ComponentId id in world.ComponentsOf(entity))
{
    string name = world.NameOf(id);
    if (world.LayoutOf(id) is not { Size: > 0 } layout)
    {
        Log.Info(name);
        continue;
    }

    byte[] bytes = new byte[layout.Size];
    world.ReadComponent(entity, id, bytes);
    foreach (ComponentField field in layout.Fields)
    {
        if (field.Kind == FieldKind.F32 && field.Count == 1)
        {
            Log.Info($"{name}.{field.Name} = {BitConverter.ToSingle(bytes.AsSpan(field.Offset))}");
        }
    }
}
```

`world.Entities(skip, rows, out int total)` lists the world's entities a page at a time, each an `EntityRow` with its id, parent, scene and archetype. It walks and sorts every entity, so keep it for a tool or a debug screen.

## In the Scripting API

- [ComponentLayout](../../api/abyss.core.componentlayout.md) and [ComponentField](../../api/abyss.core.componentfield.md): where a component's fields are.
- [FieldView\<T\>](../../api/abyss.core.fieldview-1.md): one field of every row in a chunk.
- [FieldKind](../../api/abyss.core.fieldkind.md): the kinds of field a layout describes.
- [ComponentChoice](../../api/abyss.core.componentchoice.md) and [ChoiceVariant](../../api/abyss.core.choicevariant.md): an enum and its variants.
- [ComponentTraits](../../api/abyss.core.componenttraits.md): what kind of component an id names.
- [World](../../api/abyss.core.world.md): `LayoutOf`, `ComponentByName`, `ReadComponent`, `WriteComponent`, `AddComponent`, `ChoicesIn` and `SetChoice`.

## See also

- [Rust in a game](../concepts/rust.md)
- [Systems and schedules](systems.md)
- [Transforms and parents](transforms.md)
