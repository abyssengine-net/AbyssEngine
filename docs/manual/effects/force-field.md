# Particle Force Field

A Particle Force Field is a shape that moves the particles inside it, such as wind through a doorway or a whirlpool of leaves.

## Make a force field

1. Choose **Entity ▸ Effects ▸ Particle Force Field**. The new field is a sphere of radius 1 with no force.
2. Set a force under **Forces**.
3. On each emitter the field should move, turn on the [External Forces](#external-forces) module.

## Particle Force Field

The shape moves, turns and scales with its entity.

| Property | Description |
| --- | --- |
| **Shape** | **Sphere**, **Hemisphere** (above the XZ plane), **Cylinder** (along Y) or **Box**. |
| **Start Range** | Distance from the center where the field starts to act. |
| **End Range** | How far the field reaches, such as a sphere's radius or a box's half size. |
| **Length** | Cylinder only. Length along Y. |

### Forces

Each force can be a constant, a curve over the particle's life, or random (see [Numbers that change: curves and gradients](particle-emitter.md#numbers-that-change-curves-and-gradients)). Fields act in world space, whatever the emitter's **Simulation Space**, and a particle inside several fields feels all of them.

| Group | Property | Description |
| --- | --- | --- |
| **Direction** | **X**, **Y**, **Z** | A push along the field's own axes, in units per second squared, like wind. |
| **Gravity** | **Strength** | A pull toward the center, or a cylinder's axis. Negative values push away. |
| | **Focus** | Where Gravity pulls to, from 0 (the center) to 1 (the **End Range** surface). |
| **Rotation** | **Speed** | A swirl around the field's Y axis, in units per second. |
| | **Attraction** | How strongly particles are pulled into the swirl, from 0 to 1. |
| | **Randomness** | Random tilt of each particle's swirl axis, from 0 to 1. |
| **Drag** | **Strength** | Share of speed particles lose each second. |
| | **Multiply by Size**, **Multiply by Velocity** | Slow bigger or faster particles more. |

## External Forces

Tick the **External Forces** module in an emitter's Inspector to let fields move its particles.

| Property | Description |
| --- | --- |
| **Multiplier** | Scales the strength of every field. |
| **Influenced By** | Layers whose fields act on this emitter. |

A field is on its entity's layer. Put fields on their own layers to make one emitter feel the wind while another doesn't (see [Layers](../scripting/layers.md)).

## In 2D

A flat emitter's particles feel a field where its shape crosses their plane. Pushes along Z are ignored, and **Rotation** swirls around Z.

## From code

A Particle Force Field is an engine component written in Rust. From C#, reach its fields, such as `end_range`, through its layout (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)):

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
