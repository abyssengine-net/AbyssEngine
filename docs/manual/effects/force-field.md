# Particle Force Field

A Particle Force Field is a shape that moves the particles inside it, such as wind through a doorway or a whirlpool of leaves.

## Make a force field

Choose **Entity ▸ Effects ▸ Particle Force Field**, or add the component to any entity with **Add Component**. The new field is a sphere of radius 1 with no force.

A field moves only the particles of emitters that have the **External Forces** module on, with the field's layer in **Influenced By**.

The Scene view shows a field as a hurricane icon. A selected field draws the outline of its **End Range**, and a fainter one for its **Start Range**.

## Particle Force Field

### Shape

The shape moves, turns and scales with its entity.

| Property | Description |
| --- | --- |
| **Shape** | **Sphere**, **Hemisphere** (above the XZ plane), **Cylinder** (along Y) or **Box**. |
| **Start Range** | Distance from the center where the field starts to act. |
| **End Range** | Distance the field reaches: a sphere's radius, a cylinder's distance from its axis, or a box's half size. |
| **Length** | Cylinder only. Length along Y. |

### Forces

Each force can be a constant, a curve over the particle's life, or a random value between two. See [Numbers that change: curves and gradients](particle-emitter.md#numbers-that-change-curves-and-gradients).

| Group | Property | Description |
| --- | --- | --- |
| **Direction** | **X**, **Y**, **Z** | A push along the field's own axes, in units per second squared, like wind. |
| **Gravity** | **Strength** | A pull toward the center, or a cylinder's axis, in units per second squared. Negative values push away. |
| | **Focus** | Where Gravity pulls to, from 0 (the center) to 1 (the **End Range** surface). |
| **Rotation** | **Speed** | A swirl around the field's Y axis, in units per second. Negative values reverse it. |
| | **Attraction** | How strongly particles are pulled into the swirl, from 0 to 1. The default is 0.5. |
| | **Randomness** | Random tilt of each particle's swirl axis, from 0 (none) to 1 (a quarter turn). |
| **Drag** | **Strength** | Share of speed particles lose each second. |
| | **Multiply by Size** | Slows bigger particles more. On by default. |
| | **Multiply by Velocity** | Slows faster particles more. On by default. |

Fields act in world space, whatever the emitter's **Simulation Space** is. A particle inside several fields feels all of them.

## External Forces

Tick the **External Forces** module in an emitter's Inspector to let fields move its particles.

| Property | Description |
| --- | --- |
| **Multiplier** | Scales the strength of every field. The default is 1. |
| **Influenced By** | Layers whose fields act on this emitter. The default is every layer. |

A field is on its entity's layer, set in the Inspector header. Put fields on their own layers to make one emitter feel the wind while another doesn't. See [Layers](../scripting/layers.md).

## In 2D

A flat emitter's particles move in their plane. A field acts where its shape crosses that plane. Pushes along Z are ignored, and **Rotation** swirls around Z.

## From code

A Particle Force Field is an engine component written in Rust. From C#, reach its number and checkbox fields, such as `end_range` or `gravity_focus`, through its layout (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)):

```csharp
ComponentLayout field = schedule.World.LayoutOf("ParticleForceField");
ComponentField reach = field["end_range"];

schedule.Add("Pulse fields", [field.Write()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        FieldView<float> ranges = chunk.GetFieldView<float>(0, reach);
        for (int row = 0; row < ranges.Length; row++)
        {
            ranges[row] = 2f + MathF.Sin(context.Frame * 0.05f);
        }
    }
});
```

## In the Scripting API

- [ComponentLayout](../../api/abyss.core.componentlayout.md) and [FieldView\<T\>](../../api/abyss.core.fieldview-1.md)

## See also

- [Particle Emitter](particle-emitter.md)
- [Layers](../scripting/layers.md)
