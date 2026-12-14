# Characters

A Character Controller 3D moves an entity by the velocity your code sets, sliding along what it meets. It walks up slopes and steps, rides moving platforms and stops at walls.

## Character Controller 3D

The controller moves the entity's [Rigidbody 3D](bodies.md#rigidbody-3d) as a Kinematic body, in the shape of a collider on the same entity. A [Capsule Collider 3D](bodies.md#capsule-collider-3d) stands upright and suits a person, but its round foot rolls off an edge and slides up onto one. A [Cylinder Collider 3D](bodies.md#cylinder-collider-3d) also stands upright, and is flat underneath: it stands on an edge as long as any part of it is over it, which suits a first-person game. A [Box Collider 3D](bodies.md#box-collider-3d) stays aligned with the world and meets edges and walls flat, which suits a game of blocks. A capsule or cylinder stands upright whatever its **Direction**. When you add the controller, the editor also adds a Kinematic Rigidbody 3D if it's missing, and a fitted capsule if the entity has no capsule, cylinder or box collider.

| Property | Description |
| --- | --- |
| **Slope Limit** | The steepest slope it walks up, in degrees. It slides down steeper ones. Default 45. |
| **Step Offset** | The highest step it walks onto from the ground, in meters. In the air it climbs nothing, so a jump must clear a ledge to land on it. Default 0.3. |
| **Snap To Ground** | How far down it looks for ground when walking down slopes and steps, in meters. Default 0.3. |
| **Max Strength** | The most force it pushes dynamic bodies with, in newtons. Default 100. |

Its Rigidbody 3D sets the rest. **Linear Velocity** walks and jumps, **Gravity Scale** sets how hard it falls, and **Mass** sets how hard it pushes. Up is opposite the **Gravity** of the [Physics 3D settings](bodies.md#physics-3d-settings). Raycasts, overlaps and triggers find a character like any body.

## What the last step left

These fields hold what the character touched in the last step. They show in the Inspector's **Debug** view.

| Field | Description |
| --- | --- |
| `IsGrounded` | It stands on something no steeper than **Slope Limit**. |
| `Ground` | The body it stands on, or ground, as an `EntityRef`: `None` when it stands on nothing. |
| `GroundNormal` | The unit normal of the ground. Zero off the ground. |
| `OnWall` | Something steeper than **Slope Limit** is beside it. |
| `OnCeiling` | Something facing down, as steeply as a wall, is above it. |

## Walk and jump

Set the body's velocity from a fixed system, which runs after the physics step. Keep the fall speed in Y and set X and Z from the input (see [Input actions](../input/actions.md)).

```csharp
// In a plugin's Build. A fixed system sees each press once, in the step after it.
ComponentType<Rigidbody3D> rigidbody = world.Component<Rigidbody3D>();
ComponentType<CharacterController3D> character = world.Component<CharacterController3D>();

schedule.Fixed.Add("Walk", [rigidbody.Write(), character.Read()], context =>
{
    Vector2 move = context.Input.Vector(Actions.Player.Move);
    bool jump = context.Input.Pressed(Actions.Player.Jump);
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
});
```

## Forces and moves

[Forces and impulses](bodies.md#move-a-body-from-code) change a character's velocity by its mass, and torques do nothing. `MovePosition` and `MoveRotation` act as setting its `Transform` does. A [joint](joints.md) holds a character only to a Dynamic body, which the character drags along.

## Root motion

A character takes the root motion of an Animator on its entity or under it. Tick **Apply Root Motion** on the Animator, and the character moves by the clips' travel, stopping at walls and climbing slopes and steps. See [Root motion](../animation/clips.md#root-motion).

## In a networked game

A character the server moves shows its player what they press a round trip late. To have the player's own character answer at once, set **Movement** to **Predicted** on its prefab's **Networked**, and walk it from a predicted fixed system by the player's [input](../multiplayer/replication.md#inputs):

```csharp
[AbyssSystem(Fixed = true, Predicted = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Walk(ref Rigidbody3D body, in CharacterController3D character, in Steer steer)
{
    body.LinearVelocity.X = steer.Move.X * 4f;
    body.LinearVelocity.Z = -steer.Move.Y * 4f;
    if (steer.Jump && character.IsGrounded)
    {
        body.LinearVelocity.Y = 5f;
    }
}
```

The player's game moves its character at once, and the server moves its own by the same input a little later. Where the two differ, the player's game puts its character where the server has it, with the server's Rigidbody 3D, and walks it again over the steps since, through the world as it is now, by the root motion each of those steps took (see [Predicted movement](../multiplayer/replication.md#predicted-movement)). As steps are walked again, the character pushes nothing and weighs on nothing, and forces, impulses and moves asked of `Physics3D` are dropped: what those steps did was done as they were first taken.

On a player, every other networked body is where its server or its owner puts it: a Kinematic body following its Transform, which pushes what it meets and carries what stands on it. Another player's character follows its Transform the same way, and its controller still says what it stands on and touches. Only characters are predicted: a body that is no character is moved by its server, whatever its **Movement**.

## See also

- [Replication](../multiplayer/replication.md)
- [Bodies and colliders](bodies.md)
- [What touched and what is in the way](queries.md)
- [Input actions](../input/actions.md)
- Scripting API: [CharacterController3D](../../api/abyss.physics3d.charactercontroller3d.md), [Rigidbody3D](../../api/abyss.physics3d.rigidbody3d.md), [Physics3D](../../api/abyss.physics3d.physics3d.md)
