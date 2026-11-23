# Characters

A Character Controller 2D moves an entity by the velocity your code sets, sliding along what it meets. It walks up slopes and steps, rides moving platforms and pushes crates.

## Character Controller 2D

The controller moves the entity's Rigidbody 2D as a Kinematic body, in the shape of the [Capsule Collider 2D](bodies.md#capsule-collider-2d) on the same entity. Without a capsule, it moves through everything. Adding the controller in the editor also adds the Rigidbody 2D and a fitted capsule if they're missing.

| Property | Description |
| --- | --- |
| **Slope Limit** | The steepest slope it walks up, in degrees. Steeper slopes act as walls. |
| **Step Offset** | The highest ledge it steps onto, in meters. |
| **Snap To Ground** | How far down it looks for ground when walking down slopes and steps, in meters. |

On its Rigidbody 2D, set **Linear Velocity** X to walk and Y to jump. **Gravity Scale** sets how hard it falls, 0 for a top-down game. **Mass** sets how hard it pushes dynamic bodies.

Up is opposite the **Gravity** of the Physics 2D settings.

### What the last step left

After each step, the controller records what the character touches. These fields show only in the Inspector's **Debug** view.

| Field | Description |
| --- | --- |
| `IsGrounded` | It stands on something no steeper than **Slope Limit**. |
| `Ground` | The body it stands on, or ground. 0 for none. |
| `GroundNormal` | The unit normal of the ground. Zero off the ground. |
| `OnWall` | Something steeper than **Slope Limit** is beside it. |
| `OnCeiling` | Something facing down is above it. |

## Walk and jump

Move a character from a fixed system. A frame can have no fixed step, so a frame system records a button press until a step uses it:

```csharp
// In a plugin's Build.
World world = schedule.World;
ComponentType<Rigidbody2D> rigidbody = world.Component<Rigidbody2D>();
ComponentType<CharacterController2D> character = world.Component<CharacterController2D>();
bool jump = false;

schedule.Add("Jump input", [character.Read()], context => jump |= context.Input.Pressed(Actions.Player.Jump));

schedule.Fixed.Add("Walk", [rigidbody.Write(), character.Read()], context =>
{
    Vector2 move = context.Input.Vector(Actions.Player.Move);
    foreach (Chunk chunk in context.Chunks)
    {
        Span<Rigidbody2D> bodies = chunk.GetSpan<Rigidbody2D>(0);
        ReadOnlySpan<CharacterController2D> characters = chunk.GetReadOnlySpan<CharacterController2D>(1);
        for (int row = 0; row < bodies.Length; row++)
        {
            Vector2 velocity = bodies[row].LinearVelocity;
            velocity.X = move.X * 4f;
            if (jump && characters[row].IsGrounded)
            {
                velocity.Y = 7f;   // seven meters a second up, from the ground only
            }

            bodies[row].LinearVelocity = velocity;
        }
    }

    jump = false;
});
```

`Actions.Player.Move` and `Actions.Player.Jump` come from your input settings (see [Input actions](../input/actions.md)). For a top-down game, set **Gravity Scale** to 0 and set both X and Y from the move.

## Drop through a one-way platform

To drop a character through a one-way platform, stop the two from meeting until it has fallen clear, then let them meet again (see [Pairs that do not meet](queries.md#pairs-that-do-not-meet)):

```csharp
// In a fixed system, when the player presses Drop while IsGrounded. ground: its CharacterController2D.Ground.
Physics2D physics = context.Services.Get<Physics2D>();
ComponentId oneWay = world.Component<PlatformEffector2D>().Id;
if (world.ComponentsOf(ground).Contains(oneWay))
{
    physics.IgnoreCollision(player, ground);   // falls through it from the next step
}

// About 0.4 seconds later, from a fixed system:
physics.IgnoreCollision(player, ground, false);   // met again, from above
```

## See also

- [Bodies and colliders](bodies.md)
- [Contacts and queries](queries.md)
- [Input actions](../input/actions.md)
- Scripting API: [CharacterController2D](../../api/abyss.physics2d.charactercontroller2d.md), [Rigidbody2D](../../api/abyss.physics2d.rigidbody2d.md), [Physics2D](../../api/abyss.physics2d.physics2d.md)
