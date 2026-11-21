# Characters

A Character Controller 2D moves an entity by the velocity your code sets, sliding along what it meets. It walks up slopes and steps, rides moving platforms and pushes crates.

## Character Controller 2D

The controller moves the entity's Rigidbody 2D as a Kinematic body, whatever its **Type** says, in the shape of the [Capsule Collider 2D](bodies.md#capsule-collider-2d) on the same entity. When you add it in the editor, it also adds a Kinematic Rigidbody 2D with **Freeze Rotation** on and a fitted capsule, if they're missing.

| Property | Description |
| --- | --- |
| **Slope Limit** | The steepest slope it walks up, in degrees. Steeper slopes act as walls. Default 45. |
| **Step Offset** | The highest ledge it steps onto, in meters. Default 0.2. |
| **Snap To Ground** | How far down it looks for ground when walking down slopes and steps, in meters. Default 0.1. |

Its Rigidbody 2D sets the rest. Set **Linear Velocity** X to walk and Y to jump. **Gravity Scale** sets how hard it falls, 0 for a top-down game. **Mass** sets how hard it pushes and how much it weighs on what it stands on. **Interpolate** smooths it between steps.

## How a character moves

Each fixed step, the character moves by its velocity and slides along what it meets. Afterward, its velocity loses what went into walls and ceilings, and its downward speed on the ground. So walking up a slope doesn't launch it, and landing on a slope doesn't start a slide.

- It walks up slopes up to **Slope Limit** and steps up to **Step Offset** without sliding.
- It stays on the ground within **Snap To Ground** when walking down.
- It rides moving platforms, and keeps their speed when it jumps or walks off.
- It pushes dynamic bodies by mass, so a crate its own weight slides and a heavy one barely moves.
- Other bodies treat it as Kinematic. Things rest on it, and triggers and queries find it.
- It jumps up through a [Platform Effector 2D](bodies.md#platform-effector-2d), lands on it and walks through its sides.

Up is opposite the **Gravity** of the Physics 2D settings.

## What the last step left

After each step, the controller records what the character touches, so a system can decide, for example, whether it can jump. These fields show only in the Inspector's **Debug** view.

| Field | Description |
| --- | --- |
| `IsGrounded` | It stands on something no steeper than **Slope Limit**. |
| `Ground` | The body it stands on, or ground. 0 for none. |
| `GroundNormal` | The unit normal of the ground. Zero off the ground. |
| `OnWall` | Something steeper than **Slope Limit** is beside it. |
| `OnCeiling` | Something facing down is above it. |

## Walk and jump

Move a character from a fixed system, which runs after the physics step. A button press belongs to a frame, and a frame can have no fixed step, so a frame system records the press until a step uses it:

```csharp
using System.Numerics;
using Abyss.Core;
using Abyss.Physics2D;
using MyGame;

[assembly: AbyssPlugin<WalkingPlugin>]

namespace MyGame;

public sealed class WalkingPlugin : IPlugin
{
    private const float Speed = 4f;
    private const float JumpSpeed = 7f;

    public void Build(Schedule schedule)
    {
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
                    velocity.X = move.X * Speed;
                    if (jump && characters[row].IsGrounded)
                    {
                        velocity.Y = JumpSpeed;   // seven meters a second up, from the ground only
                    }

                    bodies[row].LinearVelocity = velocity;
                }
            }

            jump = false;
        });
    }
}
```

`Actions.Player.Move` and `Actions.Player.Jump` come from your input settings (see [Input actions](../input/actions.md)). For a top-down game, set **Gravity Scale** to 0 and set both X and Y from the move.

## Drop through a one-way platform

To drop a character through a one-way platform, stop the two from meeting until it has fallen clear, then let them meet again. Here a `Drop` action starts it:

```csharp
// In the plugin's Build, beside the walking systems above.
ComponentId oneWay = world.Component<PlatformEffector2D>().Id;
var dropped = new Dictionary<ulong, (ulong Platform, double Until)>();
bool drop = false;

schedule.Add("Drop input", [character.Read()], context => drop |= context.Input.Pressed(Actions.Player.Drop));

schedule.Fixed.Add("Drop through", [character.Read()], context =>
{
    Physics2D physics = context.Services.Get<Physics2D>();
    double now = world.Time.ElapsedTime;
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<CharacterController2D> characters = chunk.GetReadOnlySpan<CharacterController2D>(0);
        ReadOnlySpan<ulong> entities = chunk.Entities;
        for (int row = 0; row < entities.Length; row++)
        {
            ulong under = characters[row].Ground;
            if (drop && characters[row].IsGrounded && world.ComponentsOf(under).Contains(oneWay))
            {
                physics.IgnoreCollision(entities[row], under);   // falls through it from the next step
                dropped[entities[row]] = (under, now + 0.4);
            }
        }
    }

    foreach (var (player, (platform, until)) in dropped.ToArray())
    {
        if (now >= until)
        {
            physics.IgnoreCollision(player, platform, false);   // met again, from above
            dropped.Remove(player);
        }
    }

    drop = false;
});
```

See [Pairs that do not meet](queries.md#pairs-that-do-not-meet) for `IgnoreCollision`.

## Notes

- A character with no Capsule Collider 2D on its own entity moves straight through whatever is in its way.

## See also

- [Bodies and colliders](bodies.md)
- [Contacts and queries](queries.md)
- [Input actions](../input/actions.md)
- Scripting API: [CharacterController2D](../../api/abyss.physics2d.charactercontroller2d.md), [Rigidbody2D](../../api/abyss.physics2d.rigidbody2d.md), [Physics2D](../../api/abyss.physics2d.physics2d.md)
