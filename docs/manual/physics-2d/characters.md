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
| `Ground` | The body it stands on, or ground, as an `EntityRef`: `None` when it stands on nothing. |
| `GroundNormal` | The unit normal of the ground. Zero off the ground. |
| `OnWall` | Something steeper than **Slope Limit** is beside it. |
| `OnCeiling` | Something facing down is above it. |

## Walk and jump

Move a character from a fixed system. It sees each button press once, in the step after it (see [In a fixed system](../input/actions.md#in-a-fixed-system)):

```csharp
// In a plugin's Build.
World world = schedule.World;
ComponentType<Rigidbody2D> rigidbody = world.Component<Rigidbody2D>();
ComponentType<CharacterController2D> character = world.Component<CharacterController2D>();

schedule.Fixed.Add("Walk", [rigidbody.Write(), character.Read()], context =>
{
    Vector2 move = context.Input.Vector(Actions.Player.Move);
    bool jump = context.Input.Pressed(Actions.Player.Jump);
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
});
```

`Actions.Player.Move` and `Actions.Player.Jump` come from your input settings (see [Input actions](../input/actions.md)). For a top-down game, set **Gravity Scale** to 0 and set both X and Y from the move.

## Drop through a one-way platform

To drop a character through a one-way platform, stop the two from meeting until it has fallen clear, then let them meet again (see [Pairs that do not meet](queries.md#pairs-that-do-not-meet)):

```csharp
// In a fixed system, when the player presses Drop while IsGrounded. ground: its CharacterController2D.Ground.Entity.
Physics2D physics = context.Services.Get<Physics2D>();
ComponentId oneWay = world.Component<PlatformEffector2D>().Id;
if (world.ComponentsOf(ground).Contains(oneWay))
{
    physics.IgnoreCollision(player, ground);   // falls through it from the next step
}

// About 0.4 seconds later, from a fixed system:
physics.IgnoreCollision(player, ground, false);   // met again, from above
```

## In a networked game

A character the server moves shows its player what they press a round trip late. To have the player's own character answer at once, set **Movement** to **Predicted** on its prefab's **Networked**, and walk it from a predicted fixed system by the player's [input](../multiplayer/replication.md#inputs):

```csharp
[AbyssSystem(Fixed = true, Predicted = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Walk(ref Rigidbody2D body, in CharacterController2D character, in Steer steer)
{
    body.LinearVelocity.X = steer.Move.X * 4f;
    if (steer.Jump && character.IsGrounded)
    {
        body.LinearVelocity.Y = 7f;
    }
}
```

The player's game moves its character at once, and the server moves its own by the same input a little later. Where the two differ, the player's game puts its character where the server has it, with the server's Rigidbody 2D, and walks it again over the steps since, through the world as it is now (see [Predicted movement](../multiplayer/replication.md#predicted-movement)). As steps are walked again, the character pushes nothing, and forces, impulses and moves asked of `Physics2D` are dropped: what those steps did was done as they were first taken.

On a player, every other networked body is where its server or its owner puts it: a Kinematic body following its Transform, which pushes what it meets and carries what stands on it. Its controller still says what it stands on and touches. Only characters are predicted: a body that is no character is moved by its server, whatever its **Movement**.

## See also

- [Replication](../multiplayer/replication.md)
- [Bodies and colliders](bodies.md)
- [Contacts and queries](queries.md)
- [Input actions](../input/actions.md)
- Scripting API: [CharacterController2D](../../api/abyss.physics2d.charactercontroller2d.md), [Rigidbody2D](../../api/abyss.physics2d.rigidbody2d.md), [Physics2D](../../api/abyss.physics2d.physics2d.md)
