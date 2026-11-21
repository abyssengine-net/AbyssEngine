# Characters

A Character Controller 3D moves an entity by the velocity your code sets, sliding along what it meets. It walks up slopes and steps, rides moving platforms and stops at walls.

## Character Controller 3D

The controller is built on Jolt's character. It moves the entity's [Rigidbody 3D](bodies.md#rigidbody-3d) as a Kinematic body, whatever its **Type** says, in the shape of a collider on the same entity:

- A [Capsule Collider 3D](bodies.md#capsule-collider-3d) stands upright, whatever its **Direction** says. It suits a person.
- A [Box Collider 3D](bodies.md#box-collider-3d) stays aligned with the world. It stands on an edge while any part of it is over it and meets walls flat, where a capsule rolls off edges and up low steps. It suits a game of blocks.

When you add the controller in the editor, it also adds a Kinematic Rigidbody 3D and a fitted Capsule Collider 3D, if they're missing. The Inspector warns you if the entity has no capsule or box, or if its capsule lies along X or Z.

| Property | Description |
| --- | --- |
| **Slope Limit** | The steepest slope it walks up, from 0 to 90 degrees. It slides down steeper slopes. Default 45. |
| **Step Offset** | The highest step it walks onto, in meters. Default 0.3. |
| **Snap To Ground** | How far down it looks for ground when walking down slopes and steps, in meters. Default 0.3. |
| **Max Strength** | The most force it pushes dynamic bodies with, in newtons. Default 100, enough for a crate but not a truck. |

Its Rigidbody 3D sets the rest. Set **Linear Velocity** to walk and jump. **Gravity Scale** sets how hard it falls, and up is opposite the **Gravity** of the [Physics 3D settings](bodies.md#physics-3d-settings). **Mass** sets how hard it pushes and how much it weighs on what it stands on. **Interpolate** smooths it between steps.

## How a character moves

Each fixed step, the character moves by its velocity and slides along what it meets. Afterward, its velocity loses what went into walls and ceilings, and its downward speed on the ground.

- It walks up slopes up to **Slope Limit** and steps up to **Step Offset** without sliding.
- It stays on the ground within **Snap To Ground** when walking down.
- It rides moving platforms, and keeps their speed when it jumps or walks off.
- It pushes dynamic bodies by its mass, up to **Max Strength**.
- The rest of the world treats it as a Kinematic body. Raycasts, overlaps and triggers find it, things rest on it and other characters stop against it.

## What the last step left

After each step, the controller records what the character touches, so a system can decide, for example, whether it can jump. These fields show only in the Inspector's **Debug** view.

| Field | Description |
| --- | --- |
| `IsGrounded` | It stands on something no steeper than **Slope Limit**. |
| `Ground` | The body it stands on, or ground. 0 for none. |
| `GroundNormal` | The unit normal of the ground. Zero off the ground. |
| `OnWall` | Something steeper than **Slope Limit** is beside it. |
| `OnCeiling` | Something facing down, as steeply as a wall, is above it. |

## Walk and jump

Set the body's velocity from a fixed system, which runs after the physics step. Keep the fall speed in Y and set X and Z from the input. `Actions.Player.Move` and `Actions.Player.Jump` are input actions every project starts with (see [Input actions](../input/actions.md)).

```csharp
using System.Numerics;
using Abyss.Core;
using Abyss.Physics3D;
using MyGame;

[assembly: AbyssPlugin<WalkingPlugin>]

namespace MyGame;

public sealed class WalkingPlugin : IPlugin
{
    private const float Speed = 4f;
    private const float JumpSpeed = 5f;

    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentType<Rigidbody3D> rigidbody = world.Component<Rigidbody3D>();
        ComponentType<CharacterController3D> character = world.Component<CharacterController3D>();
        bool jump = false;

        // A press belongs to a frame, and a frame may have no fixed step: keep it until a step takes it.
        schedule.Add("Read jump", [character.Read()], context => jump |= context.Input.Pressed(Actions.Player.Jump));

        schedule.Fixed.Add("Walk", [rigidbody.Write(), character.Read()], context =>
        {
            Vector2 move = context.Input.Vector(Actions.Player.Move);
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Rigidbody3D> bodies = chunk.GetSpan<Rigidbody3D>(0);
                ReadOnlySpan<CharacterController3D> characters = chunk.GetReadOnlySpan<CharacterController3D>(1);
                for (int row = 0; row < bodies.Length; row++)
                {
                    Vector3 velocity = bodies[row].LinearVelocity;
                    velocity.X = move.X * Speed;
                    velocity.Z = -move.Y * Speed;
                    if (jump && characters[row].IsGrounded)
                    {
                        velocity.Y = JumpSpeed;
                    }

                    bodies[row].LinearVelocity = velocity;
                }
            }

            jump = false;
        });
    }
}
```

Use `OnWall` and `OnCeiling` for a wall jump or to cut a jump short.

## Forces and moves

`Physics3D` calls act on a character by its mass:

- `AddImpulse` and `AddForce` change its velocity. Torques do nothing, since a character stays upright.
- `MovePosition` puts it in place instantly, as setting its `Transform` does.
- `MoveRotation` turns it, as setting its `Transform` rotation does. Its shape stays upright.

See [Move a body from code](bodies.md#move-a-body-from-code). A [joint](joints.md) doesn't hold a character.

## Root motion

A character takes the root motion of an animator on its entity or under it, such as a model instance. Tick **Apply Root Motion** on the Animator, and the character moves instead of the animator. Each fixed step, it moves by the clips' travel as if by velocity, so it stops at walls and climbs slopes and steps. It also turns about its up axis by the clips' rotation. After the step, its **Linear Velocity** across the ground is still what your code set. See [Root motion](../animation/clips.md#root-motion).

## See also

- [Bodies and colliders](bodies.md)
- [What touched and what is in the way](queries.md)
- [Input actions](../input/actions.md)
- Scripting API: [CharacterController3D](../../api/abyss.physics3d.charactercontroller3d.md), [Rigidbody3D](../../api/abyss.physics3d.rigidbody3d.md), [Physics3D](../../api/abyss.physics3d.physics3d.md)
