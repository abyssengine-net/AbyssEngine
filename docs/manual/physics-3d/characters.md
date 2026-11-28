# Characters

A Character Controller 3D moves an entity by the velocity your code sets, sliding along what it meets. It walks up slopes and steps, rides moving platforms and stops at walls.

## Character Controller 3D

The controller moves the entity's [Rigidbody 3D](bodies.md#rigidbody-3d) as a Kinematic body, in the shape of a collider on the same entity. A [Capsule Collider 3D](bodies.md#capsule-collider-3d) stands upright and suits a person. A [Box Collider 3D](bodies.md#box-collider-3d) stays aligned with the world and meets edges and walls flat, which suits a game of blocks. When you add the controller, the editor also adds a Kinematic Rigidbody 3D and a fitted capsule if they're missing.

| Property | Description |
| --- | --- |
| **Slope Limit** | The steepest slope it walks up, in degrees. It slides down steeper ones. Default 45. |
| **Step Offset** | The highest step it walks onto, in meters. Default 0.3. |
| **Snap To Ground** | How far down it looks for ground when walking down slopes and steps, in meters. Default 0.3. |
| **Max Strength** | The most force it pushes dynamic bodies with, in newtons. Default 100. |

Its Rigidbody 3D sets the rest. **Linear Velocity** walks and jumps, **Gravity Scale** sets how hard it falls, and **Mass** sets how hard it pushes. Up is opposite the **Gravity** of the [Physics 3D settings](bodies.md#physics-3d-settings). Raycasts, overlaps and triggers find a character like any body.

## What the last step left

These fields hold what the character touched in the last step. They show in the Inspector's **Debug** view.

| Field | Description |
| --- | --- |
| `IsGrounded` | It stands on something no steeper than **Slope Limit**. |
| `Ground` | The body it stands on, or ground. 0 for none. |
| `GroundNormal` | The unit normal of the ground. Zero off the ground. |
| `OnWall` | Something steeper than **Slope Limit** is beside it. |
| `OnCeiling` | Something facing down, as steeply as a wall, is above it. |

## Walk and jump

Set the body's velocity from a fixed system, which runs after the physics step. Keep the fall speed in Y and set X and Z from the input (see [Input actions](../input/actions.md)).

```csharp
// In a plugin's Build. A frame may have no fixed step, so keep a press until a step takes it.
ComponentType<Rigidbody3D> rigidbody = world.Component<Rigidbody3D>();
ComponentType<CharacterController3D> character = world.Component<CharacterController3D>();
bool jump = false;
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
            velocity.X = move.X * 4f;
            velocity.Z = -move.Y * 4f;
            if (jump && characters[row].IsGrounded)
            {
                velocity.Y = 5f;
            }

            bodies[row].LinearVelocity = velocity;
        }
    }

    jump = false;
});
```

## Forces and moves

[Forces and impulses](bodies.md#move-a-body-from-code) change a character's velocity by its mass, and torques do nothing. `MovePosition` and `MoveRotation` act as setting its `Transform` does. A [joint](joints.md) holds a character only to a Dynamic body, which the character drags along.

## Root motion

A character takes the root motion of an Animator on its entity or under it. Tick **Apply Root Motion** on the Animator, and the character moves by the clips' travel, stopping at walls and climbing slopes and steps. See [Root motion](../animation/clips.md#root-motion).

## See also

- [Bodies and colliders](bodies.md)
- [What touched and what is in the way](queries.md)
- [Input actions](../input/actions.md)
- Scripting API: [CharacterController3D](../../api/abyss.physics3d.charactercontroller3d.md), [Rigidbody3D](../../api/abyss.physics3d.rigidbody3d.md), [Physics3D](../../api/abyss.physics3d.physics3d.md)
