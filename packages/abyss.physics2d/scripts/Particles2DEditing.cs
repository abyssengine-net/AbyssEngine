using Abyss.Core;
using Abyss.Physics2D;

[assembly: AbyssPlugin<Particles2DEditing>]

namespace Abyss.Physics2D;

/// <summary>
/// While the game is edited, a Box2D world of the editor's own kept in step with the entities -
/// bodies and ground made, moved and taken away as they are, never stepped and nothing written back -
/// so particles meet the scene's 2D colliders in the Scene panel as they will as the game plays.
/// While it plays, the game's world is the one they meet; see <see cref="ParticleColliders2D"/>.
/// </summary>
[EditorOnly]
public sealed class Particles2DEditing : IPlugin
{
    private readonly PhysicsWorld2D _physics = new();

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        World world = schedule.World;

        ResourceType<Physics2DPlugin.Turn> turn = world.RegisterResource<Physics2DPlugin.Turn>();
        world.InsertResource(turn);
        ResourceType<Physics2DSettings> settings = world.Resource<Physics2DSettings>();
        bool Idle() => world.GameMode != GameMode.Editing;

        Physics2DPlugin.Gathering(schedule, world, _physics, turn, Idle);
        schedule.Add("Physics 2D for particles", [world.Transform().Read(), world.Component<Rigidbody2D>().Read()], default, [settings.Read(), turn.Write()], context =>
        {
            if (Idle())
            {
                _physics.Forget();
                return;
            }

            _physics.Sync(world, context.Resource<Physics2DSettings>(0).Value, context.Chunks);
            _physics.Offer(ParticleColliders2D.Of(world));
        });
    }

    /// <inheritdoc/>
    /// <remarks>As the editor builds its plugins again, for a rebuilt game, or closes it: the world let go of, and the provider with it, which the plugins built next register again.</remarks>
    public void Stopping(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _physics.Dispose();
        ParticleColliders2D.Drop(world);
    }
}
