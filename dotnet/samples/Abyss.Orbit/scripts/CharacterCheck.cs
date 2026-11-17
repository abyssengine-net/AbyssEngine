using System.Numerics;
using Abyss.Core;
using Abyss.Orbit;
using Abyss.Physics2D;

[assembly: AbyssPlugin<CharacterCheck>]

namespace Abyss.Orbit;

/// <summary>
/// Character Controller 2D, to try it: every character walked by Move's left and right at four
/// meters a second, and sent up at seven by Jump while it stands, by a fixed system after Physics
/// 2D's step; and what each stands on and touches logged as it changes.
/// </summary>
public sealed class CharacterCheck : IPlugin
{
    private const float Speed = 4f;
    private const float JumpSpeed = 7f;

    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentType<Rigidbody2D> rigidbody = world.Component<Rigidbody2D>();
        ComponentType<CharacterController2D> character = world.Component<CharacterController2D>();
        var said = new Dictionary<ulong, string>();
        bool jump = false;

        // A press is a frame's, and a frame may have no step: held until a step takes it.
        schedule.Add("Character check jump", [character.Read()], context => jump |= context.Input.Pressed(Actions.Player.Jump));

        schedule.Fixed.Add("Character check", [rigidbody.Write(), character.Read()], context =>
        {
            Vector2 move = context.Input.Vector(Actions.Player.Move);
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Rigidbody2D> bodies = chunk.GetSpan<Rigidbody2D>(0);
                ReadOnlySpan<CharacterController2D> characters = chunk.GetReadOnlySpan<CharacterController2D>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    CharacterController2D stood = characters[row];
                    Vector2 velocity = bodies[row].LinearVelocity;
                    velocity.X = move.X * Speed;
                    if (jump && stood.IsGrounded)
                    {
                        velocity.Y = JumpSpeed;
                    }

                    bodies[row].LinearVelocity = velocity;

                    string now = stood.IsGrounded
                        ? $"standing on {Name(stood.Ground)}{(stood.OnWall ? ", at a wall" : "")}{(stood.OnCeiling ? ", under a ceiling" : "")}"
                        : $"in the air{(stood.OnWall ? ", at a wall" : "")}{(stood.OnCeiling ? ", under a ceiling" : "")}";
                    if (!said.TryGetValue(entities[row], out string? before) || before != now)
                    {
                        Log.Info($"{Name(entities[row])}: {now}");
                        said[entities[row]] = now;
                    }
                }
            }

            jump = false;
        });

        string Name(ulong entity) => world.EntityName(entity) ?? $"#{entity}";
    }
}
