using System.Numerics;
using Abyss.Core;
using Abyss.Orbit;
using Abyss.Physics3D;

[assembly: AbyssPlugin<Character3DCheck>]

namespace Abyss.Orbit;

/// <summary>
/// Character Controller 3D, to try it: every character walked by Move at four meters a second - up
/// away from the camera, along -Z, and across along X - and sent up at five by Jump while it stands, by
/// a fixed system after Physics 3D's step; and what each stands on and touches logged as it changes.
/// </summary>
public sealed class Character3DCheck : IPlugin
{
    private const float Speed = 4f;
    private const float JumpSpeed = 5f;

    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        ComponentType<Rigidbody3D> rigidbody = world.Component<Rigidbody3D>();
        ComponentType<CharacterController3D> character = world.Component<CharacterController3D>();
        var said = new Dictionary<ulong, string>();
        bool jump = false;

        // A press is a frame's, and a frame may have no step: held until a step takes it.
        schedule.Add("Character 3D check jump", [character.Read()], context => jump |= context.Input.Pressed(Actions.Player.Jump));

        schedule.Fixed.Add("Character 3D check", [rigidbody.Write(), character.Read()], context =>
        {
            Vector2 move = context.Input.Vector(Actions.Player.Move);
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Rigidbody3D> bodies = chunk.GetSpan<Rigidbody3D>(0);
                ReadOnlySpan<CharacterController3D> characters = chunk.GetReadOnlySpan<CharacterController3D>(1);
                ReadOnlySpan<ulong> entities = chunk.Entities;
                for (int row = 0; row < entities.Length; row++)
                {
                    CharacterController3D stood = characters[row];
                    Vector3 velocity = bodies[row].LinearVelocity;
                    velocity.X = move.X * Speed;
                    velocity.Z = -move.Y * Speed;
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
